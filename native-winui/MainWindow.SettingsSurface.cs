using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;
using System.Globalization;
using VitanCut.WinUI.Controls;

namespace VitanCut.WinUI;

public sealed partial class MainWindow
{
    private SettingsSurface _settingsSurface = new();
    private Grid SettingsPage => _settingsSurface.SettingsPage;
    private Grid SettingsColumnsHost => _settingsSurface.SettingsColumnsHost;
    private StackPanel SettingsLeftColumn => _settingsSurface.SettingsLeftColumn;
    private Border ProductSettingsPanel => _settingsSurface.ProductSettingsPanel;
    private ComboBox MaterialPickerOrderBox => _settingsSurface.MaterialPickerOrderBox;
    private StackPanel AppearancePanel => _settingsSurface.AppearancePanel;
    private ComboBox LanguageBox => _settingsSurface.LanguageBox;
    private RadioButtons ThemeSelector => _settingsSurface.ThemeSelector;
    private RadioButtons AccentSelector => _settingsSurface.AccentSelector;
    private RadioButtons InterfaceScaleSelector => _settingsSurface.InterfaceScaleSelector;
    private ToggleSwitch AcrylicBackgroundSwitch => _settingsSurface.AcrylicBackgroundSwitch;
    private ToggleSwitch MoreTransparencySwitch => _settingsSurface.MoreTransparencySwitch;
    private ToggleSwitch AnimationsSwitch => _settingsSurface.AnimationsSwitch;
    private ComboBox AnimationSpeedBox => _settingsSurface.AnimationSpeedBox;
    private ToggleSwitch CursorRevealSwitch => _settingsSurface.CursorRevealSwitch;
    private ComboBox CursorRevealRadiusBox => _settingsSurface.CursorRevealRadiusBox;
    private StackPanel CuttingPanel => _settingsSurface.CuttingPanel;
    private ComboBox CutExportFormatBox => _settingsSurface.CutExportFormatBox;
    private ComboBox CutFileNameFormatBox => _settingsSurface.CutFileNameFormatBox;
    private NumberBox CutTrimBox => _settingsSurface.CutTrimBox;
    private NumberBox CutGapBox => _settingsSurface.CutGapBox;
    private RadioButton SettingsEvent1 => _settingsSurface.SettingsEvent1;
    private RadioButton SettingsEvent2 => _settingsSurface.SettingsEvent2;
    private RadioButton SettingsEvent3 => _settingsSurface.SettingsEvent3;
    private RadioButton SettingsEvent4 => _settingsSurface.SettingsEvent4;
    private RadioButton SettingsEvent5 => _settingsSurface.SettingsEvent5;
    private RadioButton GreenRemainderButton => _settingsSurface.GreenRemainderButton;
    private RadioButton RedRemainderButton => _settingsSurface.RedRemainderButton;
    private ToggleSwitch ContrastCutLinesSwitch => _settingsSurface.ContrastCutLinesSwitch;
    private StackPanel DetailingPanel => _settingsSurface.DetailingPanel;
    private ComboBox DetailingExportFormatBox => _settingsSurface.DetailingExportFormatBox;
    private ComboBox DetailingFileNameFormatBox => _settingsSurface.DetailingFileNameFormatBox;
    private ToggleSwitch DetailingImagesSwitch => _settingsSurface.DetailingImagesSwitch;
    private StackPanel SettingsRightColumn => _settingsSurface.SettingsRightColumn;
    private StackPanel DatabasePanel => _settingsSurface.DatabasePanel;
    private Button SettingsEvent6 => _settingsSurface.SettingsEvent6;
    private Button SettingsEvent7 => _settingsSurface.SettingsEvent7;
    private Border CloudCard => _settingsSurface.CloudCard;
    private Border CloudIconSurface => _settingsSurface.CloudIconSurface;
    private StackPanel CloudHeaderText => _settingsSurface.CloudHeaderText;
    private TextBlock CloudDescription => _settingsSurface.CloudDescription;
    private Grid CloudLoginGrid => _settingsSurface.CloudLoginGrid;
    private TextBox CloudEmailBox => _settingsSurface.CloudEmailBox;
    private PasswordBox CloudPasswordBox => _settingsSurface.CloudPasswordBox;
    private Button CloudSignInButton => _settingsSurface.CloudSignInButton;
    private ProgressBar CloudOperationProgress => _settingsSurface.CloudOperationProgress;
    private Border CloudStatusBadge => _settingsSurface.CloudStatusBadge;
    private StackPanel CloudActionsPanel => _settingsSurface.CloudActionsPanel;
    private Button SettingsEvent8 => _settingsSurface.SettingsEvent8;
    private Button SettingsEvent9 => _settingsSurface.SettingsEvent9;
    private TextBlock CloudSyncStatusText => _settingsSurface.CloudSyncStatusText;
    private InfoBar DatabaseInfoBar => _settingsSurface.DatabaseInfoBar;

    private void BindSettingsSurface()
    {
        AddReserveSettings();
        _settingsSurface.MaterialPickerOrderBox.SelectionChanged += MaterialPickerOrderChanged;
        _settingsSurface.LanguageBox.SelectionChanged += LanguageChanged;
        _settingsSurface.ThemeSelector.SelectionChanged += ThemeChanged;
        _settingsSurface.AccentSelector.SelectionChanged += AccentChanged;
        _settingsSurface.InterfaceScaleSelector.SelectionChanged += InterfaceScaleChanged;
        _settingsSurface.AcrylicBackgroundSwitch.Toggled += AcrylicBackgroundToggled;
        _settingsSurface.MoreTransparencySwitch.Toggled += MoreTransparencyToggled;
        _settingsSurface.BackgroundMotionBox.SelectionChanged += BackgroundMotionChanged;
        _settingsSurface.AnimationsSwitch.Toggled += AnimationsToggled;
        _settingsSurface.AnimationSpeedBox.SelectionChanged += AnimationSpeedChanged;
        _settingsSurface.CursorRevealSwitch.Toggled += CursorRevealToggled;
        _settingsSurface.CursorRevealRadiusBox.SelectionChanged += CursorRevealRadiusChanged;
        _settingsSurface.CutExportFormatBox.SelectionChanged += CutExportFormatChanged;
        _settingsSurface.CutFileNameFormatBox.SelectionChanged += CutFileNameFormatChanged;
        _settingsSurface.CutTrimBox.ValueChanged += CutLayoutOptionsChanged;
        _settingsSurface.CutGapBox.ValueChanged += CutLayoutOptionsChanged;
        void SaveCutText(DependencyObject sender, DependencyProperty property)
        {
            if (_loadingSettings) return;
            if (double.TryParse(CutTrimBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var trim) &&
                double.TryParse(CutGapBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var gap) &&
                double.IsFinite(trim) && double.IsFinite(gap) && trim >= 0 && gap >= 0 &&
                (trim != App.Preferences.Current.CutTrim || gap != App.Preferences.Current.CutGap))
                App.Preferences.SetCutLayoutOptions(trim, gap);
        }
        CutTrimBox.RegisterPropertyChangedCallback(NumberBox.TextProperty, SaveCutText);
        CutGapBox.RegisterPropertyChangedCallback(NumberBox.TextProperty, SaveCutText);
        _settingsSurface.SettingsEvent1.Click += CutColorClick;
        _settingsSurface.SettingsEvent2.Click += CutColorClick;
        _settingsSurface.SettingsEvent3.Click += CutColorClick;
        _settingsSurface.SettingsEvent4.Click += CutColorClick;
        _settingsSurface.SettingsEvent5.Click += CutColorClick;
        _settingsSurface.GreenRemainderButton.Click += RemainderColorClick;
        _settingsSurface.RedRemainderButton.Click += RemainderColorClick;
        _settingsSurface.ContrastCutLinesSwitch.Toggled += ContrastCutLinesToggled;
        _settingsSurface.DetailingExportFormatBox.SelectionChanged += DetailingExportFormatChanged;
        _settingsSurface.DetailingFileNameFormatBox.SelectionChanged += DetailingFileNameFormatChanged;
        _settingsSurface.DetailingImagesSwitch.Toggled += DetailingImagesToggled;
        _settingsSurface.SettingsEvent6.Click += ImportDatabaseClick;
        _settingsSurface.SettingsEvent7.Click += ExportDatabaseClick;
        _settingsSurface.CloudSignInButton.Click += CloudSignInClick;
        _settingsSurface.SettingsEvent8.Click += DownloadCloudDatabaseClick;
        _settingsSurface.SettingsEvent9.Click += PublishCloudDatabaseClick;
    }
}
