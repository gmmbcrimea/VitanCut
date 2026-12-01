using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using VitanCut.WinUI.Models;

namespace VitanCut.WinUI.Services;

public static class ProjectClipboard
{
    private static List<Product> _products = [];
    private static Product? _source;
    private static HashSet<string> _details = [];
    public static bool HasProducts => _products.Count > 0;
    public static bool HasDetails => _details.Count > 0;
    private static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;
    public static void CopyProducts(IEnumerable<Product> products) => _products = products.Select(Clone).ToList();
    public static List<Product> PasteProducts() => _products.Select(source =>
    {
        var copy = Clone(source);
        copy.Id = Ids.NewId();
        copy.CreatedAt = DateTimeOffset.Now;
        var ids = copy.Details.ToDictionary(d => d.Id, _ => Ids.NewId());
        foreach (var detail in copy.Details)
        {
            detail.LengthExpr = FormulaEvaluator.RemapReferences(detail.LengthExpr, ids);
            detail.WidthExpr = FormulaEvaluator.RemapReferences(detail.WidthExpr, ids);
            detail.Id = ids[detail.Id];
        }
        foreach (var size in copy.FixedSizes) size.Id = Ids.NewId();
        return copy;
    }).ToList();

    public static void CopyDetails(Product source, IEnumerable<Detail> details)
    {
        _source = Clone(source);
        _details = details.Where(d => !d.IsGeneratedEdgeBand && !d.IsGeneratedLeg).Select(d => d.Id).ToHashSet();
    }
    public static List<Detail> PasteDetails(Product target)
    {
        if (_source is not { } source) return [];
        var selected = source.Details.Where(d => _details.Contains(d.Id)).ToList();
        var ids = selected.ToDictionary(d => d.Id, _ => Ids.NewId());
        string Formula(string text)
        {
            text = Regex.Replace(text, @"\[\[detail:([^:\]]+):(length|width)\]\]", m =>
            {
                var id = m.Groups[1].Value;
                if (ids.TryGetValue(id, out var replacement)) return $"[[detail:{replacement}:{m.Groups[2].Value}]]";
                if (source.Id == target.Id && target.Details.Any(d => d.Id == id)) return m.Value;
                var linked = source.Details.FirstOrDefault(d => d.Id == id)
                    ?? throw new InvalidOperationException("Деталь, на которую ссылается формула, удалена");
                var result = FormulaEvaluator.Evaluate(source, linked, m.Groups[2].Value == "width");
                if (!result.IsValid) throw new InvalidOperationException(result.Error);
                return "(" + result.Value.ToString("R", CultureInfo.InvariantCulture) + ")";
            });
            var sizes = source.FixedSizes.Where(s => !string.IsNullOrWhiteSpace(s.Name))
                .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            if (source.Id != target.Id && sizes.Count > 0)
                text = Regex.Replace(text, @"(?<![\p{L}\p{N}_])(?:" + string.Join("|", sizes.OrderByDescending(s => s.Name.Length).Select(s => Regex.Escape(s.Name))) + @")(?![\p{L}\p{N}_])",
                    m => "(" + sizes.First(s => s.Name.Equals(m.Value, StringComparison.OrdinalIgnoreCase)).Value.ToString("R", CultureInfo.InvariantCulture) + ")", RegexOptions.IgnoreCase);
            return text;
        }
        return selected.Select(detail =>
        {
            var copy = Clone(detail);
            copy.Id = ids[detail.Id];
            copy.LengthExpr = Formula(copy.LengthExpr);
            copy.WidthExpr = Formula(copy.WidthExpr);
            return copy;
        }).ToList();
    }
}
