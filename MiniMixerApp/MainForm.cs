using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MiniMixerApp;

public class MainForm : Form
{
    internal enum UiIconKind
    {
        Refresh,
        Add,
        Profile,
        Grip,
        Minus,
        ChevronRight,
        ChevronUp,
        ChevronDown,
        Trash,
        Close,
        Drag
    }

    private readonly AudioSessionService _audioService = new();
    private MixerConfig _config = new();
    private Dictionary<string, AppSessionInfo> _activeSessions = new(StringComparer.OrdinalIgnoreCase);

    private readonly DoubleBufferedFlowLayoutPanel _unassignedPanel = new();
    private readonly DoubleBufferedFlowLayoutPanel _channelsPanel = new();
    private readonly Label _statusLabel = new();
    private readonly ToolTip _toolTip = new();
    private readonly Panel _profilePanel = new();
    private readonly Label _profileNameLabel = new();
    private readonly Label _profilePathLabel = new();
    private readonly Label _profileHotkeyStatusLabel = new();
    private readonly Label _profileSceneStatusLabel = new();
    private readonly ListBox _sceneListBox = new();
    private readonly Label _sceneEmptyLabel = new();
    private readonly CheckBox _minimizeToTrayCheckBox = new();
    private readonly CheckBox _startWithWindowsCheckBox = new();
    private readonly CheckBox _startMinimizedCheckBox = new();
    private readonly NotifyIcon _trayIcon = new();

    private readonly Dictionary<string, AppCardRefs> _unassignedAppCards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ChannelCardRefs> _channelCards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Bitmap> _appIconCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UnassignedAppOverride> _unassignedAppOverrides = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UnassignedAppOverride> _soloUnassignedRestoreStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pendingChannelApplyIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PendingAppApply> _pendingAppApplies = new(StringComparer.OrdinalIgnoreCase);
    private int _audioApplyWorkerActive;
    private int _sessionRefreshWorkerActive;
    private bool _pendingSessionRefresh;
    private bool _pendingSessionRefreshUi;
    private bool _pendingSessionRefreshMetersOnly;

    private SplitContainer? _mainSplit;
    private Panel? _contentHost;
    private System.Windows.Forms.Timer? _refreshTimer;
    private System.Windows.Forms.Timer? _channelApplyTimer;
    private System.Windows.Forms.Timer? _meterAnimationTimer;
    private bool _rebuilding;
    private bool _loadComplete;
    private bool _isUserAdjustingSlider;
    private bool _applyingUiState;
    private DateTime _lastUserInteractionUtc = DateTime.MinValue;
    private UiState _uiState = new();
    private string _currentProfilePath = ConfigService.GetDefaultProfilePath();
    private readonly HashSet<Keys> _heldSelectorKeys = new();
    private readonly List<Keys> _heldSelectorOrder = new();
    private string? _pendingHotkeyChannelId;
    private string? _activeHotkeyChannelId;
    private string? _soloChannelId;
    private string? _lastAppliedSceneName;
    private bool _allowExit;
    private bool _suspendHotkeyHandling;
    private IntPtr _keyboardHookHandle = IntPtr.Zero;
    private GlobalKeyboardHook.HookProc? _keyboardHookProc;

    private static readonly Color AppBackgroundColor = Color.FromArgb(34, 38, 44);
    private static readonly Color HeaderFooterBackColor = Color.FromArgb(40, 44, 52);
    private static readonly Color SectionTitleColor = Color.FromArgb(235, 238, 242);

    private static readonly Color CardBorderColor = Color.FromArgb(78, 84, 94);
    private static readonly Color MutedBorderColor = Color.FromArgb(124, 78, 78);
    private static readonly Color ActiveBorderColor = Color.FromArgb(78, 110, 92);
    private static readonly Color HotkeyBorderColor = Color.FromArgb(110, 180, 255);
    private static readonly Color HotkeyButtonBackColor = Color.FromArgb(64, 88, 118);
    private static readonly Color HotkeyGlowBackColor = Color.FromArgb(52, 72, 98);
    private static readonly Color SubPanelBackColor = Color.FromArgb(42, 46, 54);

    private static readonly Color ChannelCardBackColor = Color.FromArgb(48, 53, 61);
    private static readonly Color ActiveCardBackColor = Color.FromArgb(42, 62, 48);
    private static readonly Color InactiveCardBackColor = Color.FromArgb(54, 58, 66);
    private static readonly Color MutedCardBackColor = Color.FromArgb(69, 46, 46);

    private static readonly Color ActiveStatusColor = Color.FromArgb(120, 220, 140);
    private static readonly Color InactiveStatusColor = Color.FromArgb(165, 170, 178);
    private static readonly Color MutedStatusColor = Color.FromArgb(240, 150, 150);
    private static readonly Color SoloBorderColor = Color.FromArgb(255, 196, 94);
    private static readonly Color SoloButtonBackColor = Color.FromArgb(120, 92, 48);
    private static readonly Color SoloAccentTextColor = Color.FromArgb(255, 226, 166);
    private static readonly Color MutedButtonBackColor = Color.FromArgb(88, 58, 58);
    private static readonly Color MutedAccentTextColor = Color.FromArgb(245, 182, 182);

    private static readonly Color NormalLabelColor = Color.FromArgb(235, 238, 242);
    private static readonly Color DimmedLabelColor = Color.FromArgb(160, 166, 176);

    private static readonly Color ChannelDropHighlightColor = Color.FromArgb(58, 72, 98);
    private static readonly Color DragHandleBackColor = Color.FromArgb(60, 65, 74);

    private static readonly Color ButtonBackColor = Color.FromArgb(60, 65, 74);
    private static readonly Color ButtonHoverBackColor = Color.FromArgb(72, 78, 89);
    private static readonly Color ButtonBorderColor = Color.FromArgb(92, 98, 110);
    private static readonly Color ButtonTextColor = Color.FromArgb(235, 238, 242);
    private static readonly ToolStripRenderer DarkMenuRenderer = new DarkMenuRenderer();

    private static readonly Color TextBoxBackColor = Color.FromArgb(38, 42, 49);
    private static readonly Color TextBoxBorderHintColor = Color.FromArgb(80, 86, 96);
    private static readonly Color TextBoxTextColor = Color.FromArgb(235, 238, 242);
    private static readonly Color SliderTrackColor = Color.FromArgb(53, 58, 66);
    private static readonly Color SliderFillColor = Color.FromArgb(110, 180, 255);
    private static readonly Color SliderThumbColor = Color.FromArgb(235, 238, 242);
    private static readonly Color SliderDisabledTrackColor = Color.FromArgb(66, 70, 78);
    private static readonly Color SliderDisabledThumbColor = Color.FromArgb(140, 146, 156);

    private const int AppCardHeight = 106;
    private const int UnassignedAppCardHeight = 110;
    private const int ChannelHeaderHeight = 36;
    private const int ChannelControlsHeight = 40;
    private const int ChannelAppsTop = 92;
    private const int ChannelOuterPaddingBottom = 100;
    private const int CollapsedChannelHeight = 96;
    private const int PlaceholderHeight = 106;
    private const int AppSlotHeight = 114;
    private const int ProfilePanelWidth = 368;

    public MainForm()
    {
        Text = "Mini Mixer";
        Width = 1560;
        Height = 920;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1250, 760);
        BackColor = AppBackgroundColor;
        ForeColor = NormalLabelColor;
        Icon = BrandAssets.CreateAppIcon();
        KeyPreview = true;
        HandleCreated += (_, _) => DarkModeHelper.TryApplyWindowDarkMode(Handle);

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer,
            true);
        UpdateStyles();

        BuildLayout();

        Load += (_, _) =>
        {
            _uiState = LoadUiState();
            _currentProfilePath = ConfigService.ResolveProfilePath(_uiState.ProfilePath);
            _config = ConfigService.Load(_currentProfilePath);
            ApplyWindowUiState();
            UpdateProfileStatus();
            SyncKeyboardHookState();
            _loadComplete = true;
            SafeRefresh();
        };

        Shown += (_, _) =>
        {
            if (_mainSplit is null)
            {
                return;
            }

            _mainSplit.Panel1MinSize = 760;
            _mainSplit.Panel2MinSize = 320;

            ApplySavedSplitterOrDefault();
            RebuildUi();
            RefreshEmptyChannelPlaceholders();

            if (_uiState.StartMinimizedToTray)
            {
                BeginInvoke(new Action(MinimizeToTray));
            }
        };

        ResizeEnd += (_, _) =>
        {
            if (_loadComplete)
            {
                if (!_applyingUiState)
                {
                    SaveUiState();
                }

                RebuildUi();
                RefreshEmptyChannelPlaceholders();
            }
        };

        Move += (_, _) =>
        {
            if (_loadComplete && !_applyingUiState && WindowState == FormWindowState.Normal)
            {
                SaveUiState();
            }
        };

        Resize += (_, _) =>
        {
            if (_loadComplete && WindowState == FormWindowState.Minimized)
            {
                ShowInTaskbar = true;
            }
        };

        KeyUp += MainForm_KeyUp;

        FormClosing += (sender, e) =>
        {
            if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
            {
                var choice = CloseMiniMixerDialog.ShowDialog(this);

                if (choice == CloseMiniMixerChoice.Cancel)
                {
                    e.Cancel = true;
                    return;
                }

                if (choice == CloseMiniMixerChoice.MinimizeToTray)
                {
                    CommitPendingChannelNameEdits();
                    ConfigService.Save(_config, _currentProfilePath);
                    e.Cancel = true;
                    MinimizeToTray();
                    return;
                }
            }

            CommitPendingChannelNameEdits();
            ConfigService.Save(_config, _currentProfilePath);
            SaveUiState();
            ReleaseKeyboardHook();
            _trayIcon.Visible = false;
        };

        _refreshTimer = new System.Windows.Forms.Timer();
        _refreshTimer.Interval = 120;
        _refreshTimer.Tick += (_, _) => SafeRefresh();
        _refreshTimer.Start();

        _channelApplyTimer = new System.Windows.Forms.Timer();
        _channelApplyTimer.Interval = 50;
        _channelApplyTimer.Tick += (_, _) =>
        {
            DispatchPendingAudioApplies();
        };
        _channelApplyTimer.Start();

        _meterAnimationTimer = new System.Windows.Forms.Timer();
        _meterAnimationTimer.Interval = 40;
        _meterAnimationTimer.Tick += (_, _) => AnimateMeters();
        _meterAnimationTimer.Start();

        BuildTrayIcon();
    }

    private void BuildLayout()
    {
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = HeaderFooterBackColor,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(14, 8, 14, 8)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var titleBar = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 2, 0, 0),
            BackColor = Color.Transparent
        };

        var brandMark = new BrandMark
        {
            Width = 36,
            Height = 36,
            Margin = new Padding(0, 4, 2, 0)
        };

        var title = new Label
        {
            Text = "Mini Mixer",
            AutoSize = true,
            Font = new Font(Font.FontFamily, 18, FontStyle.Bold),
            ForeColor = SectionTitleColor,
            Margin = new Padding(0, 4, 0, 0)
        };
        titleBar.Controls.Add(brandMark);
        titleBar.Controls.Add(title);

        var buttonBar = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 4, 0, 0),
            BackColor = Color.Transparent
        };

        var refreshButton = new RoundedButton
        {
            Text = "Refresh",
            Width = 96,
            Height = 36,
            Margin = new Padding(8, 0, 0, 0)
        };
        StyleButton(refreshButton);
        ClearButtonIcon(refreshButton);
        refreshButton.Click += (_, _) => SafeRefresh();

        var createChannelButton = new RoundedButton
        {
            Text = "New Channel",
            Width = 126,
            Height = 36,
            Margin = new Padding(8, 0, 0, 0)
        };
        StyleButton(createChannelButton);
        ClearButtonIcon(createChannelButton);
        createChannelButton.Click += (_, _) => CreateChannel();

        var profileButton = new RoundedButton
        {
            Text = "Profile",
            Width = 96,
            Height = 36,
            Margin = new Padding(8, 0, 0, 0)
        };
        StyleButton(profileButton);
        ClearButtonIcon(profileButton);
        profileButton.Click += (_, _) => ToggleProfilePanel();

        buttonBar.Controls.Add(refreshButton);
        buttonBar.Controls.Add(createChannelButton);
        buttonBar.Controls.Add(profileButton);

        header.Controls.Add(titleBar, 0, 0);
        header.Controls.Add(buttonBar, 1, 0);

        _mainSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            BackColor = AppBackgroundColor,
            SplitterWidth = 8
        };

        _mainSplit.Panel1.Padding = new Padding(10);
        _mainSplit.Panel2.Padding = new Padding(10);
        _mainSplit.Panel1.BackColor = AppBackgroundColor;
        _mainSplit.Panel2.BackColor = AppBackgroundColor;
        _mainSplit.SplitterMoved += (_, _) =>
        {
            if (_loadComplete && !_applyingUiState)
            {
                SaveUiState();
            }
        };

        var channelsTitle = new Label
        {
            Text = "Channels",
            Dock = DockStyle.Top,
            Height = 32,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = SectionTitleColor
        };

        _channelsPanel.Dock = DockStyle.Fill;
        _channelsPanel.FlowDirection = FlowDirection.TopDown;
        _channelsPanel.WrapContents = false;
        _channelsPanel.AutoScroll = true;
        _channelsPanel.Padding = new Padding(0);
        _channelsPanel.Margin = new Padding(0);
        _channelsPanel.BackColor = AppBackgroundColor;
        DarkModeHelper.TryApplyDarkTheme(_channelsPanel);

        _mainSplit.Panel1.Controls.Add(_channelsPanel);
        _mainSplit.Panel1.Controls.Add(channelsTitle);

        var unassignedTitle = new Label
        {
            Text = "Unassigned Active Apps",
            Dock = DockStyle.Top,
            Height = 32,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = SectionTitleColor
        };

        _unassignedPanel.Dock = DockStyle.Fill;
        _unassignedPanel.FlowDirection = FlowDirection.TopDown;
        _unassignedPanel.WrapContents = false;
        _unassignedPanel.AutoScroll = true;
        _unassignedPanel.Padding = new Padding(0);
        _unassignedPanel.Margin = new Padding(0);
        _unassignedPanel.BackColor = AppBackgroundColor;
        DarkModeHelper.TryApplyDarkTheme(_unassignedPanel);

        _mainSplit.Panel2.Controls.Add(_unassignedPanel);
        _mainSplit.Panel2.Controls.Add(unassignedTitle);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            Padding = new Padding(10, 4, 10, 4),
            BackColor = HeaderFooterBackColor
        };

        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.Text = "Ready";
        _statusLabel.ForeColor = NormalLabelColor;
        footer.Controls.Add(_statusLabel);

        BuildProfilePanel();

        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = AppBackgroundColor
        };

        _contentHost.Controls.Add(_mainSplit);
        _contentHost.Controls.Add(_profilePanel);

        Controls.Add(_contentHost);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private void StyleButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = ButtonBorderColor;
        button.FlatAppearance.MouseDownBackColor = ButtonHoverBackColor;
        button.FlatAppearance.MouseOverBackColor = ButtonHoverBackColor;
        button.BackColor = ButtonBackColor;
        button.ForeColor = ButtonTextColor;
        button.UseVisualStyleBackColor = false;

        if (button is RoundedButton roundedButton)
        {
            roundedButton.CornerRadius = button.Height >= 36 ? 9 : 7;
        }
    }

    private void ApplyButtonIcon(Button button, UiIconKind iconKind, bool iconOnly = false)
    {
        button.Image?.Dispose();
        button.Image = BrandAssets.CreateUiIcon(iconKind, 14, button.ForeColor);
        button.ImageAlign = ContentAlignment.MiddleLeft;
        button.TextImageRelation = TextImageRelation.ImageBeforeText;
        button.Padding = iconOnly ? new Padding(0) : new Padding(8, 0, 10, 0);

        if (iconOnly)
        {
            button.Text = string.Empty;
            button.ImageAlign = ContentAlignment.MiddleCenter;
        }
    }

    private void ClearButtonIcon(Button button)
    {
        button.Image?.Dispose();
        button.Image = null;
        button.ImageAlign = ContentAlignment.MiddleCenter;
        button.TextImageRelation = TextImageRelation.Overlay;
        button.Padding = Padding.Empty;
        button.TextAlign = ContentAlignment.MiddleCenter;
    }

    private string GetFriendlyAppTitle(AppAssignment app, AppSessionInfo? activeSession)
    {
        if (activeSession is not null && !string.IsNullOrWhiteSpace(activeSession.DisplayName))
        {
            return activeSession.DisplayName;
        }

        if (!string.IsNullOrWhiteSpace(app.DisplayName))
        {
            return app.DisplayName;
        }

        return Path.GetFileNameWithoutExtension(app.ProcessName);
    }

    private Image? GetAppIcon(AppSessionInfo? activeSession, string processName)
    {
        string cacheKey = !string.IsNullOrWhiteSpace(activeSession?.ExecutablePath)
            ? activeSession.ExecutablePath
            : processName;

        if (_appIconCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        if (string.IsNullOrWhiteSpace(activeSession?.ExecutablePath) || !File.Exists(activeSession.ExecutablePath))
        {
            return null;
        }

        try
        {
            using var extracted = Icon.ExtractAssociatedIcon(activeSession.ExecutablePath);
            if (extracted is null)
            {
                return null;
            }

            var bitmap = new Bitmap(extracted.ToBitmap(), new Size(18, 18));
            _appIconCache[cacheKey] = bitmap;
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private void BuildProfilePanel()
    {
        _profilePanel.Dock = DockStyle.Right;
        _profilePanel.Width = ProfilePanelWidth;
        _profilePanel.Visible = false;
        _profilePanel.Padding = new Padding(12);
        _profilePanel.BackColor = AppBackgroundColor;

        var shell = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = HeaderFooterBackColor,
            CornerRadius = 16,
            BorderColor = CardBorderColor,
            BorderThickness = 1,
            Padding = new Padding(14)
        };

        var title = new Label
        {
            Text = "Settings & Profile",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = SectionTitleColor
        };

        var activeLabel = new Label
        {
            Text = "Active Profile",
            Dock = DockStyle.Top,
            Height = 20,
            ForeColor = DimmedLabelColor,
            Margin = new Padding(0, 10, 0, 0)
        };

        _profileNameLabel.Dock = DockStyle.Top;
        _profileNameLabel.Height = 28;
        _profileNameLabel.Font = new Font(Font, FontStyle.Bold);
        _profileNameLabel.ForeColor = NormalLabelColor;

        _profilePathLabel.Dock = DockStyle.Top;
        _profilePathLabel.Height = 36;
        _profilePathLabel.ForeColor = DimmedLabelColor;
        _profilePathLabel.AutoEllipsis = true;

        _profileHotkeyStatusLabel.Dock = DockStyle.Top;
        _profileHotkeyStatusLabel.Height = 46;
        _profileHotkeyStatusLabel.ForeColor = ActiveStatusColor;
        _profileHotkeyStatusLabel.AutoEllipsis = false;

        _profileSceneStatusLabel.Dock = DockStyle.Top;
        _profileSceneStatusLabel.Height = 24;
        _profileSceneStatusLabel.ForeColor = Color.FromArgb(205, 210, 220);

        var launchOptionsLabel = new Label
        {
            Text = "Launch Options",
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = SectionTitleColor
        };

        ConfigureProfileCheckBox(_minimizeToTrayCheckBox, "Minimize to tray", (_, _) =>
        {
            _uiState.MinimizeToTray = _minimizeToTrayCheckBox.Checked;
            SaveUiState();
            RefreshProfilePanel();
        });

        ConfigureProfileCheckBox(_startWithWindowsCheckBox, "Start with Windows", (_, _) =>
        {
            _uiState.StartWithWindows = _startWithWindowsCheckBox.Checked;
            SetStartupRegistration(_uiState.StartWithWindows);
            SaveUiState();
            RefreshProfilePanel();
        });

        ConfigureProfileCheckBox(_startMinimizedCheckBox, "Start minimized to tray", (_, _) =>
        {
            _uiState.StartMinimizedToTray = _startMinimizedCheckBox.Checked;
            SaveUiState();
            RefreshProfilePanel();
        });

        var launchOptionsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 6, 0, 10)
        };
        launchOptionsPanel.Controls.Add(_minimizeToTrayCheckBox);
        launchOptionsPanel.Controls.Add(_startWithWindowsCheckBox);
        launchOptionsPanel.Controls.Add(_startMinimizedCheckBox);

        var profileActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 156,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 8, 0, 0)
        };

        profileActions.Controls.Add(CreateProfilePanelButton("Switch", (_, _) => SelectProfile()));
        profileActions.Controls.Add(CreateProfilePanelButton("New", (_, _) => CreateProfile()));
        profileActions.Controls.Add(CreateProfilePanelButton("Duplicate", (_, _) => DuplicateProfile()));
        profileActions.Controls.Add(CreateProfilePanelButton("Rename", (_, _) => RenameProfile()));
        profileActions.Controls.Add(CreateProfilePanelButton("Delete", (_, _) => DeleteProfile()));
        profileActions.Controls.Add(CreateProfilePanelButton("Folder", (_, _) => OpenProfilesFolder()));
        profileActions.Controls.Add(CreateProfilePanelButton("Hotkeys", (_, _) => ShowHotkeySettings()));

        var scenesLabel = new Label
        {
            Text = "Scenes",
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font(Font, FontStyle.Bold),
            ForeColor = SectionTitleColor
        };

        var sceneButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 78,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = Color.Transparent
        };
        sceneButtons.Controls.Add(CreateProfilePanelButton("Save Current", (_, _) => SaveCurrentScene()));
        sceneButtons.Controls.Add(CreateProfilePanelButton("Apply", (_, _) =>
        {
            if (_sceneListBox.SelectedItem is MixScene scene)
            {
                ApplyScene(scene);
            }
        }));
        sceneButtons.Controls.Add(CreateProfilePanelButton("Delete", (_, _) =>
        {
            if (_sceneListBox.SelectedItem is MixScene scene)
            {
                DeleteScene(scene);
            }
        }));

        var sceneHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 6, 0, 6)
        };

        _sceneListBox.Dock = DockStyle.Fill;
        _sceneListBox.BackColor = TextBoxBackColor;
        _sceneListBox.ForeColor = NormalLabelColor;
        _sceneListBox.BorderStyle = BorderStyle.FixedSingle;
        _sceneListBox.IntegralHeight = false;
        _sceneListBox.DisplayMember = nameof(MixScene.Name);
        DarkModeHelper.TryApplyDarkTheme(_sceneListBox);

        _sceneEmptyLabel.Dock = DockStyle.Fill;
        _sceneEmptyLabel.Text = "No scenes saved yet.";
        _sceneEmptyLabel.TextAlign = ContentAlignment.MiddleCenter;
        _sceneEmptyLabel.ForeColor = DimmedLabelColor;
        _sceneEmptyLabel.Visible = false;

        sceneHost.Controls.Add(_sceneListBox);
        sceneHost.Controls.Add(_sceneEmptyLabel);

        shell.Controls.Add(sceneHost);
        shell.Controls.Add(sceneButtons);
        shell.Controls.Add(scenesLabel);
        shell.Controls.Add(launchOptionsPanel);
        shell.Controls.Add(launchOptionsLabel);
        shell.Controls.Add(profileActions);
        shell.Controls.Add(_profileSceneStatusLabel);
        shell.Controls.Add(_profileHotkeyStatusLabel);
        shell.Controls.Add(_profilePathLabel);
        shell.Controls.Add(_profileNameLabel);
        shell.Controls.Add(activeLabel);
        shell.Controls.Add(title);

        _profilePanel.Controls.Add(shell);
    }

    private RoundedButton CreateProfilePanelButton(string text, EventHandler onClick)
    {
        var button = new RoundedButton
        {
            Text = text,
            Width = text.Length > 10 ? 140 : text.Length > 7 ? 112 : 96,
            Height = 34,
            Margin = new Padding(0, 0, 8, 8)
        };
        StyleButton(button);
        ClearButtonIcon(button);
        button.Click += onClick;
        return button;
    }

    private void BuildTrayIcon()
    {
        _trayIcon.Text = "Mini Mixer";
        _trayIcon.Icon = Icon;
        _trayIcon.Visible = true;
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        var trayMenu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            BackColor = HeaderFooterBackColor,
            ForeColor = NormalLabelColor
        };
        ApplyMenuTheme(trayMenu);
        trayMenu.Opening += (_, _) => RebuildTrayMenu(trayMenu);
        RebuildTrayMenu(trayMenu);

        _trayIcon.ContextMenuStrip = trayMenu;
    }

    private void RebuildTrayMenu(ContextMenuStrip trayMenu)
    {
        trayMenu.Items.Clear();

        string profileName = ConfigService.GetProfileName(_currentProfilePath);
        trayMenu.Items.Add(new ToolStripMenuItem($"Profile: {profileName}") { Enabled = false });

        string sceneName = string.IsNullOrWhiteSpace(_lastAppliedSceneName) ? "None" : _lastAppliedSceneName;
        trayMenu.Items.Add(new ToolStripMenuItem($"Scene: {sceneName}") { Enabled = false });

        var openItem = new ToolStripMenuItem("Open Mini Mixer");
        openItem.Click += (_, _) => RestoreFromTray();
        trayMenu.Items.Add(openItem);

        var scenesMenu = new ToolStripMenuItem("Scenes");
        var previousSceneItem = new ToolStripMenuItem("Previous Scene");
        previousSceneItem.Enabled = _config.Scenes.Count > 0;
        previousSceneItem.Click += (_, _) => TryApplyAdjacentScene(-1);
        scenesMenu.DropDownItems.Add(previousSceneItem);

        var nextSceneItem = new ToolStripMenuItem("Next Scene");
        nextSceneItem.Enabled = _config.Scenes.Count > 0;
        nextSceneItem.Click += (_, _) => TryApplyAdjacentScene(1);
        scenesMenu.DropDownItems.Add(nextSceneItem);

        if (_config.Scenes.Count > 0)
        {
            scenesMenu.DropDownItems.Add(new ToolStripSeparator());
        }

        foreach (var scene in _config.Scenes.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            var item = new ToolStripMenuItem(scene.Name);
            item.Checked = string.Equals(scene.Name, _lastAppliedSceneName, StringComparison.OrdinalIgnoreCase);
            item.Click += (_, _) => ApplyScene(scene);
            scenesMenu.DropDownItems.Add(item);
        }
        if (scenesMenu.DropDownItems.Count == 0)
        {
            scenesMenu.DropDownItems.Add(new ToolStripMenuItem("(No scenes yet)") { Enabled = false });
        }
        trayMenu.Items.Add(scenesMenu);

        trayMenu.Items.Add(new ToolStripSeparator());

        var muteAllItem = new ToolStripMenuItem("Mute All Channels");
        muteAllItem.Click += (_, _) => SetAllChannelMuteStates(true);
        trayMenu.Items.Add(muteAllItem);

        var unmuteAllItem = new ToolStripMenuItem("Unmute All Channels");
        unmuteAllItem.Click += (_, _) => SetAllChannelMuteStates(false);
        trayMenu.Items.Add(unmuteAllItem);

        var saveSceneItem = new ToolStripMenuItem("Save Current Scene");
        saveSceneItem.Click += (_, _) => SaveCurrentScene();
        trayMenu.Items.Add(saveSceneItem);

        var folderItem = new ToolStripMenuItem("Open Profiles Folder");
        folderItem.Click += (_, _) => OpenProfilesFolder();
        trayMenu.Items.Add(folderItem);

        trayMenu.Items.Add(new ToolStripSeparator());

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) =>
        {
            _allowExit = true;
            Close();
        };
        trayMenu.Items.Add(exitItem);

        ApplyMenuTheme(trayMenu);
    }

    private void SetAllChannelMuteStates(bool muted)
    {
        foreach (var channel in _config.Channels)
        {
            channel.Muted = muted;
        }

        _soloChannelId = null;
        ConfigService.Save(_config, _currentProfilePath);
        ApplySavedVolumesToActiveSessions();
        RefreshUiInPlace();
        UpdateStatusLabel(muted ? "All channels muted" : "All channels unmuted");
    }

    private void MinimizeToTray()
    {
        ShowInTaskbar = false;
        Hide();
        _trayIcon.Visible = true;
        _trayIcon.BalloonTipTitle = "Mini Mixer";
        _trayIcon.BalloonTipText = "Mini Mixer is running in the system tray.";
        _trayIcon.BalloonTipIcon = ToolTipIcon.Info;
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        ShowInTaskbar = true;
        Activate();
        _trayIcon.Visible = true;
    }

    private void ToggleProfilePanel()
    {
        _profilePanel.Visible = !_profilePanel.Visible;
        RefreshProfilePanel();
    }

    private void ConfigureProfileCheckBox(CheckBox checkBox, string text, EventHandler onChanged)
    {
        checkBox.AutoSize = true;
        checkBox.Text = text;
        checkBox.ForeColor = NormalLabelColor;
        checkBox.BackColor = Color.Transparent;
        checkBox.Margin = new Padding(0, 0, 0, 6);
        checkBox.CheckedChanged += onChanged;
    }

    private void RefreshProfilePanel()
    {
        _profileNameLabel.Text = ConfigService.GetProfileName(_currentProfilePath);
        _profilePathLabel.Text = Path.GetFileName(_currentProfilePath);
        _profileHotkeyStatusLabel.Text = $"Global Hotkeys: {(_uiState.GlobalHotkeysEnabled ? "On" : "Off")} | Step: {NormalizeHotkeyVolumeStep(_uiState.HotkeyVolumeStep)}% | Scenes: {GetSceneHotkeyActionHint()}";
        _profileSceneStatusLabel.Text = $"Active Scene: {(string.IsNullOrWhiteSpace(_lastAppliedSceneName) ? "None" : _lastAppliedSceneName)}";
        _minimizeToTrayCheckBox.Checked = _uiState.MinimizeToTray;
        _startWithWindowsCheckBox.Checked = _uiState.StartWithWindows;
        _startMinimizedCheckBox.Checked = _uiState.StartMinimizedToTray;

        _sceneListBox.BeginUpdate();
        _sceneListBox.Items.Clear();
        MixScene? selectedScene = null;
        foreach (var scene in _config.Scenes.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            _sceneListBox.Items.Add(scene);
            if (selectedScene is null && string.Equals(scene.Name, _lastAppliedSceneName, StringComparison.OrdinalIgnoreCase))
            {
                selectedScene = scene;
            }
        }
        _sceneListBox.SelectedItem = selectedScene;
        _sceneListBox.EndUpdate();

        bool hasScenes = _sceneListBox.Items.Count > 0;
        _sceneListBox.Visible = hasScenes;
        _sceneEmptyLabel.Visible = !hasScenes;
    }

    private void SetStartupRegistration(bool enabled)
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)
                ?? Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");

            if (runKey is null)
            {
                return;
            }

            const string appName = "MiniMixer";
            if (enabled)
            {
                runKey.SetValue(appName, $"\"{Application.ExecutablePath}\"");
            }
            else
            {
                runKey.DeleteValue(appName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not update startup setting.\n\n{ex.Message}", "Startup Setting");
        }
    }

    private void ApplyLabelIcon(Label label, UiIconKind iconKind)
    {
        label.Image?.Dispose();
        label.Image = BrandAssets.CreateUiIcon(iconKind, 14, label.ForeColor);
        label.Text = string.Empty;
        label.ImageAlign = ContentAlignment.MiddleCenter;
    }

    private void StyleTextBox(TextBox textBox)
    {
        textBox.BackColor = TextBoxBackColor;
        textBox.ForeColor = TextBoxTextColor;
        textBox.BorderStyle = BorderStyle.FixedSingle;
    }

    private string GetUiStatePath()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MiniMixerApp");

        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "ui-state.json");
    }

    private UiState LoadUiState()
    {
        try
        {
            var path = GetUiStatePath();
            if (!File.Exists(path))
            {
                return new UiState();
            }

            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<UiState>(json) ?? new UiState();
        }
        catch
        {
            return new UiState();
        }
    }

    private void SaveUiState()
    {
        try
        {
            if (_mainSplit is null)
            {
                return;
            }

            var bounds = WindowState == FormWindowState.Normal ? DesktopBounds : RestoreBounds;

            _uiState = new UiState
            {
                X = bounds.X,
                Y = bounds.Y,
                Width = bounds.Width,
                Height = bounds.Height,
                IsMaximized = WindowState == FormWindowState.Maximized,
                SplitterDistance = _mainSplit.SplitterDistance,
                ProfilePath = _currentProfilePath,
                GlobalHotkeysEnabled = _uiState.GlobalHotkeysEnabled,
                HotkeyVolumeStep = _uiState.HotkeyVolumeStep,
                MinimizeToTray = _uiState.MinimizeToTray,
                StartWithWindows = _uiState.StartWithWindows,
                StartMinimizedToTray = _uiState.StartMinimizedToTray
            };

            var json = JsonSerializer.Serialize(_uiState, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(GetUiStatePath(), json);
        }
        catch
        {
        }
    }

    private void ApplyWindowUiState()
    {
        try
        {
            if (_uiState.Width < 900 || _uiState.Height < 600)
            {
                return;
            }

            var savedBounds = new Rectangle(_uiState.X, _uiState.Y, _uiState.Width, _uiState.Height);
            var isVisibleOnAnyScreen = Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(savedBounds));

            if (!isVisibleOnAnyScreen)
            {
                return;
            }

            _applyingUiState = true;
            StartPosition = FormStartPosition.Manual;
            DesktopBounds = savedBounds;

            if (_uiState.IsMaximized)
            {
                WindowState = FormWindowState.Maximized;
            }
        }
        finally
        {
            _applyingUiState = false;
        }
    }

    private void ApplySavedSplitterOrDefault()
    {
        if (_mainSplit is null)
        {
            return;
        }

        int totalWidth = _mainSplit.ClientSize.Width;
        if (totalWidth <= 0)
        {
            return;
        }

        int maxAllowed = totalWidth - _mainSplit.Panel2MinSize - _mainSplit.SplitterWidth;
        int minAllowed = _mainSplit.Panel1MinSize;

        int target;
        if (_uiState.SplitterDistance > 0)
        {
            target = Math.Max(minAllowed, Math.Min(_uiState.SplitterDistance, maxAllowed));
        }
        else
        {
            int desiredLeft = (int)(totalWidth * 0.70);
            target = Math.Max(minAllowed, Math.Min(desiredLeft, maxAllowed));
        }

        if (target >= minAllowed && target <= maxAllowed)
        {
            _applyingUiState = true;
            _mainSplit.SplitterDistance = target;
            _applyingUiState = false;
        }
    }

    private void SafeRefresh()
    {
        if (!_loadComplete || _rebuilding)
        {
            return;
        }

        try
        {
            bool deferUiRefresh = ShouldDeferTimerUiRefresh();
            RequestAudioSessionRefresh(refreshUi: !deferUiRefresh, refreshMetersOnly: deferUiRefresh);
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Refresh failed: {ex.Message}";
        }
    }

    private bool ShouldDeferTimerUiRefresh()
    {
        if (_isUserAdjustingSlider)
        {
            return true;
        }

        if ((DateTime.UtcNow - _lastUserInteractionUtc).TotalMilliseconds < 150)
        {
            return true;
        }

        if (_channelCards.Values.Any(refs => refs.NameBox.Focused))
        {
            return true;
        }

        return false;
    }

    private void RequestAudioSessionRefresh(bool refreshUi = true, bool refreshMetersOnly = false)
    {
        if (Interlocked.CompareExchange(ref _sessionRefreshWorkerActive, 1, 0) != 0)
        {
            _pendingSessionRefresh = true;
            _pendingSessionRefreshUi |= refreshUi;
            _pendingSessionRefreshMetersOnly |= refreshMetersOnly;
            return;
        }

        _ = Task.Run(() =>
        {
            Dictionary<string, AppSessionInfo> sessions;
            try
            {
                sessions = _audioService.GetActiveSessions()
                    .ToDictionary(x => x.ProcessName, x => x, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(() => _statusLabel.Text = $"Refresh failed: {ex.Message}"));
                }

                Interlocked.Exchange(ref _sessionRefreshWorkerActive, 0);
                return;
            }

            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke(new Action(() => ApplyRefreshedAudioSessions(sessions, refreshUi, refreshMetersOnly)));
            }
            else
            {
                Interlocked.Exchange(ref _sessionRefreshWorkerActive, 0);
            }
        });
    }

    private void ApplyRefreshedAudioSessions(Dictionary<string, AppSessionInfo> sessions, bool refreshUi = true, bool refreshMetersOnly = false)
    {
        _activeSessions = sessions;

        ApplySavedVolumesToActiveSessions();
        if (refreshUi)
        {
            RefreshUiInPlace();
            UpdateStatusLabel();
        }
        else if (refreshMetersOnly)
        {
            RefreshMeterTargetsInPlace();
        }

        Interlocked.Exchange(ref _sessionRefreshWorkerActive, 0);

        if (_pendingSessionRefresh)
        {
            bool pendingRefreshUi = _pendingSessionRefreshUi;
            bool pendingRefreshMetersOnly = _pendingSessionRefreshMetersOnly;
            _pendingSessionRefresh = false;
            _pendingSessionRefreshUi = false;
            _pendingSessionRefreshMetersOnly = false;
            RequestAudioSessionRefresh(pendingRefreshUi, pendingRefreshMetersOnly && !pendingRefreshUi);
        }
    }

    private void RefreshUiInPlace()
    {
        _rebuilding = true;

        _channelsPanel.SuspendLayout();
        _unassignedPanel.SuspendLayout();

        try
        {
            RefreshChannelsInPlace();
            RefreshUnassignedAppsInPlace();
        }
        finally
        {
            _unassignedPanel.ResumeLayout();
            _channelsPanel.ResumeLayout();
            _rebuilding = false;
        }
    }

    private void QueueChannelApply(ChannelConfig channel)
    {
        _pendingChannelApplyIds.Add(channel.Id);
    }

    private void QueueAppApply(ChannelConfig? channel, AppAssignment app)
    {
        string key = channel is null
            ? $"unassigned|{app.ProcessName}"
            : $"{channel.Id}|{app.ProcessName}";
        _pendingAppApplies[key] = new PendingAppApply(channel?.Id, app.ProcessName, channel is null);
    }

    private void DispatchPendingAudioApplies()
    {
        if (Interlocked.CompareExchange(ref _audioApplyWorkerActive, 1, 0) != 0)
        {
            return;
        }

        List<QueuedChannelApply> channelApplies = [];
        List<QueuedStandaloneApply> standaloneApplies = [];
        try
        {
            foreach (var channelId in _pendingChannelApplyIds.ToList())
            {
                var channel = FindChannelById(channelId);
                if (channel is null)
                {
                    continue;
                }

                foreach (var app in channel.Apps)
                {
                    var session = FindSessionForAssignment(app);
                    if (session is null)
                    {
                        continue;
                    }

                    channelApplies.Add(new QueuedChannelApply(
                        session,
                        app.VolumePercent,
                        app.Muted,
                        channel.VolumePercent,
                        IsChannelEffectivelyMuted(channel)));
                }
            }

            foreach (var item in _pendingAppApplies.Values)
            {
                if (item.IsUnassigned)
                {
                    if (_activeSessions.TryGetValue(item.ProcessName, out var session))
                    {
                        var overrideState = GetUnassignedAppOverride(session);
                        standaloneApplies.Add(new QueuedStandaloneApply(
                            session,
                            overrideState?.VolumePercent ?? (int)Math.Round(session.Volume * 100),
                            overrideState?.Muted ?? session.Muted));
                    }

                    continue;
                }

                var channel = FindChannelById(item.ChannelId);
                var app = channel?.Apps.FirstOrDefault(x => string.Equals(x.ProcessName, item.ProcessName, StringComparison.OrdinalIgnoreCase));
                var sessionForApp = app is null ? null : FindSessionForAssignment(app);
                if (channel is not null && app is not null && sessionForApp is not null)
                {
                    channelApplies.Add(new QueuedChannelApply(
                        sessionForApp,
                        app.VolumePercent,
                        app.Muted,
                        channel.VolumePercent,
                        IsChannelEffectivelyMuted(channel)));
                }
            }

            _pendingChannelApplyIds.Clear();
            _pendingAppApplies.Clear();
        }
        finally
        {
            if (channelApplies.Count == 0 && standaloneApplies.Count == 0)
            {
                Interlocked.Exchange(ref _audioApplyWorkerActive, 0);
            }
        }

        if (channelApplies.Count == 0 && standaloneApplies.Count == 0)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                foreach (var apply in channelApplies)
                {
                    _audioService.ApplyVolume(apply.Session, apply.AppVolumePercent, apply.AppMuted, apply.ChannelVolumePercent, apply.ChannelMuted);
                }

                foreach (var apply in standaloneApplies)
                {
                    _audioService.ApplyStandaloneVolume(apply.Session, apply.VolumePercent, apply.Muted);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _audioApplyWorkerActive, 0);
            }
        });
    }

    private void AnimateMeters()
    {
        foreach (var refs in _channelCards.Values)
        {
            refs.Meter.AnimateStep();

            foreach (var appRefs in refs.AppCards.Values)
            {
                appRefs.Meter.AnimateStep();
            }
        }

        foreach (var refs in _unassignedAppCards.Values)
        {
            refs.Meter.AnimateStep();
        }
    }

    private void RefreshMeterTargetsInPlace()
    {
        foreach (var channel in _config.Channels)
        {
            if (!_channelCards.TryGetValue(channel.Id, out var refs))
            {
                continue;
            }

            float channelPeak = 0f;
            foreach (var app in channel.Apps)
            {
                var session = FindSessionForAssignment(app);
                if (session is null)
                {
                    continue;
                }

                float appScale = app.VolumePercent / 100f;
                float channelScale = channel.VolumePercent / 100f;
                float effectivePeak = session.PeakLevel * appScale * channelScale;

                if (IsAppEffectivelyMuted(channel, app))
                {
                    effectivePeak = 0f;
                }

                channelPeak = Math.Max(channelPeak, effectivePeak);

                if (refs.AppCards.TryGetValue(app.ProcessName, out var appRefs))
                {
                    float appMeterLevel = IsAppEffectivelyMuted(channel, app)
                        ? 0f
                        : session.PeakLevel * appScale * channelScale;
                    appRefs.Meter.SetTargetLevel(appMeterLevel);
                }
            }

            refs.Meter.SetTargetLevel(channelPeak);
        }

        var assignedProcesses = new HashSet<string>(
            _config.Channels.SelectMany(c => c.Apps).SelectMany(GetAssignmentMatchKeys),
            StringComparer.OrdinalIgnoreCase);

        foreach (var session in _activeSessions.Values)
        {
            if (assignedProcesses.Contains(session.ProcessName))
            {
                continue;
            }

            if (_unassignedAppCards.TryGetValue(session.ProcessName, out var refs))
            {
                var overrideState = GetUnassignedAppOverride(session);
                int effectiveVolumePercent = overrideState?.VolumePercent ?? (int)Math.Round(session.Volume * 100);
                bool isMuted = (overrideState?.Muted ?? session.Muted) || _soloChannelId is not null;
                float standaloneMeterLevel = isMuted ? 0f : session.PeakLevel * (effectiveVolumePercent / 100f);
                refs.Meter.SetTargetLevel(standaloneMeterLevel);
            }
        }
    }

    private void RefreshChannelsInPlace()
    {
        var currentChannelIds = new HashSet<string>(
            _config.Channels.Select(c => c.Id),
            StringComparer.OrdinalIgnoreCase);

        var existingIds = _channelCards.Keys.ToList();
        foreach (var channelId in existingIds)
        {
            if (!currentChannelIds.Contains(channelId))
            {
                var refs = _channelCards[channelId];
                _channelsPanel.Controls.Remove(refs.OuterPanel);
                refs.OuterPanel.Dispose();
                _channelCards.Remove(channelId);
            }
        }

        foreach (var channel in _config.Channels)
        {
            if (!_channelCards.TryGetValue(channel.Id, out var refs))
            {
                var control = CreateChannelCard(channel);
                _channelsPanel.Controls.Add(control);

                if (control.Tag is ChannelCardRefs createdRefs)
                {
                    _channelCards[channel.Id] = createdRefs;
                }

                continue;
            }

            if (!refs.NameBox.Focused && !string.Equals(refs.NameBox.Text, channel.Name, StringComparison.Ordinal))
            {
                refs.NameBox.Text = channel.Name;
            }

            refs.MuteButton.Text = channel.Muted ? "Unmute" : "Mute";
            refs.SoloButton.Text = string.Equals(channel.Id, _soloChannelId, StringComparison.Ordinal) ? "Unsolo" : "Solo";
            refs.UpButton.Enabled = GetChannelIndex(channel) > 0;
            refs.DownButton.Enabled = GetChannelIndex(channel) < _config.Channels.Count - 1;
            refs.HotkeyButton.Text = GetHotkeyButtonText(channel);

            var targetValue = Math.Clamp(channel.VolumePercent, 0, 100);
            if (!_isUserAdjustingSlider && refs.Slider.Value != targetValue)
            {
                refs.Slider.Value = targetValue;
            }

            refs.SliderLabel.Text = $"{channel.VolumePercent}%";

            RefreshChannelAppsInPlace(channel, refs);

            float channelPeak = 0f;
            foreach (var app in channel.Apps)
            {
                var session = FindSessionForAssignment(app);
                if (session is not null)
                {
                    float appScale = app.VolumePercent / 100f;
                    float channelScale = channel.VolumePercent / 100f;
                    float effectivePeak = session.PeakLevel * appScale * channelScale;

                    if (IsAppEffectivelyMuted(channel, app))
                    {
                        effectivePeak = 0f;
                    }

                    channelPeak = Math.Max(channelPeak, effectivePeak);
                }
            }
            refs.Meter.SetTargetLevel(channelPeak);

            bool hasAnyActiveApps = channel.Apps.Any(app =>
                FindSessionForAssignment(app) is not null);

            ApplyChannelTheme(refs, channel, channel.Muted, hasAnyActiveApps);
            UpdateChannelPlaceholder(channel, refs);
        }
    }

    private void RefreshChannelAppsInPlace(ChannelConfig channel, ChannelCardRefs refs)
    {
        var currentAppKeys = new HashSet<string>(
            channel.Apps.Select(a => a.ProcessName),
            StringComparer.OrdinalIgnoreCase);

        var existingKeys = refs.AppCards.Keys.ToList();
        foreach (var key in existingKeys)
        {
            if (!currentAppKeys.Contains(key))
            {
                var appRefs = refs.AppCards[key];
                refs.AppsPanel.Controls.Remove(appRefs.Panel);
                appRefs.Panel.Dispose();
                refs.AppCards.Remove(key);
            }
        }

        foreach (var app in channel.Apps.OrderBy(x => x.DisplayName))
        {
            var activeSession = FindSessionForAssignment(app);

            if (!refs.AppCards.TryGetValue(app.ProcessName, out var appRefs))
            {
                int cardWidth = Math.Max(280, refs.AppsPanel.DisplayRectangle.Width - refs.AppsPanel.Padding.Horizontal - 6);
                var control = CreateAppCard(channel, app, false, activeSession, cardWidth);
                refs.AppsPanel.Controls.Add(control);

                if (control.Tag is AppCardRefs createdRefs)
                {
                    refs.AppCards[app.ProcessName] = createdRefs;
                }

                continue;
            }

            appRefs.TitleLabel.Text = GetFriendlyAppTitle(app, activeSession);
            appRefs.IconBox.Image = GetAppIcon(activeSession, app.ProcessName);

            bool isActive = activeSession is not null;
            bool isMuted = IsAppEffectivelyMuted(channel, app);

            appRefs.StatusLabel.Text = isActive
                ? $"Active ({app.ProcessName})"
                : $"Inactive ({app.ProcessName})";

            appRefs.MuteButton.Text = app.Muted ? "Unmute" : "Mute";

            appRefs.SliderLabel.Text = $"{app.VolumePercent}%";

            var targetValue = Math.Clamp(app.VolumePercent, 0, 100);
            if (!_isUserAdjustingSlider && appRefs.Slider.Value != targetValue)
            {
                appRefs.Slider.Value = targetValue;
            }

            float appMeterLevel = 0f;
            if (activeSession is not null)
            {
                float appScale = app.VolumePercent / 100f;
                float channelScale = channel.VolumePercent / 100f;
                appMeterLevel = activeSession.PeakLevel * appScale * channelScale;

                if (IsAppEffectivelyMuted(channel, app))
                {
                    appMeterLevel = 0f;
                }
            }

            appRefs.Meter.SetTargetLevel(appMeterLevel);
            ApplyAppCardTheme(appRefs, channel, isActive, isMuted);
        }
    }

    private void RefreshUnassignedAppsInPlace()
    {
        var assignedProcesses = new HashSet<string>(
            _config.Channels.SelectMany(c => c.Apps).SelectMany(GetAssignmentMatchKeys),
            StringComparer.OrdinalIgnoreCase);

        var unassignedSessions = _activeSessions.Values
            .Where(x => !assignedProcesses.Contains(x.ProcessName))
            .OrderBy(x => x.DisplayName)
            .ToList();

        var currentKeys = new HashSet<string>(
            unassignedSessions.Select(x => x.ProcessName),
            StringComparer.OrdinalIgnoreCase);

        var existingKeys = _unassignedAppCards.Keys.ToList();
        foreach (var key in existingKeys)
        {
            if (!currentKeys.Contains(key))
            {
                var refs = _unassignedAppCards[key];
                _unassignedPanel.Controls.Remove(refs.Panel);
                refs.Panel.Dispose();
                _unassignedAppCards.Remove(key);
            }
        }

        var inactiveOverrideKeys = _unassignedAppOverrides.Keys
            .Where(key => !currentKeys.Contains(key))
            .ToList();
        foreach (var key in inactiveOverrideKeys)
        {
            _unassignedAppOverrides.Remove(key);
        }

        foreach (var session in unassignedSessions)
        {
            var overrideState = GetUnassignedAppOverride(session);
            int effectiveVolumePercent = overrideState?.VolumePercent ?? (int)Math.Round(session.Volume * 100);
            bool effectiveMuted = overrideState?.Muted ?? session.Muted;

            if (!_unassignedAppCards.TryGetValue(session.ProcessName, out var refs))
            {
                int unassignedWidth = Math.Max(280, _unassignedPanel.ClientSize.Width - 24);

                var control = CreateAppCard(
                    null,
                    new AppAssignment
                    {
                        ProcessName = session.ProcessName,
                        DisplayName = session.DisplayName,
                        VolumePercent = effectiveVolumePercent,
                        Muted = effectiveMuted
                    },
                    true,
                    session,
                    unassignedWidth);

                _unassignedPanel.Controls.Add(control);

                if (control.Tag is AppCardRefs createdRefs)
                {
                    _unassignedAppCards[session.ProcessName] = createdRefs;
                }
            }
            else
            {
                refs.TitleLabel.Text = GetFriendlyAppTitle(new AppAssignment
                {
                    ProcessName = session.ProcessName,
                    DisplayName = session.DisplayName
                }, session);
                refs.IconBox.Image = GetAppIcon(session, session.ProcessName);
                refs.StatusLabel.Text = $"Active ({session.ProcessName})";
                refs.MuteButton.Text = effectiveMuted ? "Unmute" : "Mute";
                refs.SliderLabel.Text = $"{effectiveVolumePercent}%";

                var sliderValue = Math.Clamp(effectiveVolumePercent, 0, 100);
                if (!_isUserAdjustingSlider && refs.Slider.Value != sliderValue)
                {
                    refs.Slider.Value = sliderValue;
                }

                bool isMuted = effectiveMuted || _soloChannelId is not null;

                float standaloneMeterLevel = session.PeakLevel * (effectiveVolumePercent / 100f);
                if (isMuted)
                {
                    standaloneMeterLevel = 0f;
                }

                refs.Meter.SetTargetLevel(standaloneMeterLevel);
                ApplyAppCardTheme(refs, null, true, isMuted);
            }
        }
    }

    private void ApplySavedVolumesToActiveSessions()
    {
        var assignedKeys = new HashSet<string>(
            _config.Channels.SelectMany(c => c.Apps).SelectMany(GetAssignmentMatchKeys),
            StringComparer.OrdinalIgnoreCase);

        foreach (var channel in _config.Channels)
        {
            foreach (var app in channel.Apps)
            {
                var session = FindSessionForAssignment(app);
                if (session is not null)
                {
                    _audioService.ApplyVolume(
                        session,
                        app.VolumePercent,
                        app.Muted,
                        channel.VolumePercent,
                        IsChannelEffectivelyMuted(channel));
                }
            }
        }

        bool muteUnassigned = _soloChannelId is not null;
        foreach (var session in _activeSessions.Values)
        {
            if (assignedKeys.Contains(session.ProcessName))
            {
                continue;
            }

            var overrideState = GetUnassignedAppOverride(session);
            if (muteUnassigned)
            {
                _audioService.ApplyVolume(
                    session,
                    overrideState?.VolumePercent ?? (int)Math.Round(session.Volume * 100),
                    overrideState?.Muted ?? session.Muted,
                    100,
                    true);
            }
            else
            {
                var restoreState = _soloUnassignedRestoreStates.TryGetValue(session.ProcessName, out var savedState)
                    ? savedState
                    : overrideState ?? new UnassignedAppOverride((int)Math.Round(session.Volume * 100), session.Muted);
                _audioService.ApplyStandaloneVolume(session, restoreState.VolumePercent, restoreState.Muted);
            }
        }
    }

    private UnassignedAppOverride? GetUnassignedAppOverride(AppSessionInfo session)
    {
        return _unassignedAppOverrides.TryGetValue(session.ProcessName, out var state)
            ? state
            : null;
    }

    private int GetChannelIndex(ChannelConfig channel)
    {
        return _config.Channels.FindIndex(c => ReferenceEquals(c, channel));
    }

    private ChannelConfig? FindChannelByName(string name)
    {
        return _config.Channels.FirstOrDefault(c =>
            string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private ChannelConfig? FindChannelById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return _config.Channels.FirstOrDefault(c =>
            string.Equals(c.Id, id, StringComparison.Ordinal));
    }

    private ChannelConfig? FindChannelByHotkey(Keys key)
    {
        return _config.Channels.FirstOrDefault(c => c.Hotkey == key);
    }

    private IEnumerable<string> GetAssignmentMatchKeys(AppAssignment app)
    {
        if (!string.IsNullOrWhiteSpace(app.ProcessName))
        {
            yield return app.ProcessName;
        }

        foreach (var alias in app.MatchAliases)
        {
            if (!string.IsNullOrWhiteSpace(alias))
            {
                yield return alias;
            }
        }
    }

    private AppSessionInfo? FindSessionForAssignment(AppAssignment app)
    {
        foreach (var key in GetAssignmentMatchKeys(app))
        {
            if (_activeSessions.TryGetValue(key, out var session))
            {
                return session;
            }
        }

        return null;
    }

    private bool IsChannelEffectivelyMuted(ChannelConfig channel)
    {
        return channel.Muted || (_soloChannelId is not null && !string.Equals(channel.Id, _soloChannelId, StringComparison.Ordinal));
    }

    private bool IsAppEffectivelyMuted(ChannelConfig channel, AppAssignment app)
    {
        return app.Muted || IsChannelEffectivelyMuted(channel);
    }

    private bool IsUnassignedEffectivelyMuted(AppSessionInfo session)
    {
        return session.Muted || _soloChannelId is not null;
    }

    private void MoveChannel(ChannelConfig channel, int direction)
    {
        int index = GetChannelIndex(channel);
        if (index < 0)
        {
            return;
        }

        int newIndex = index + direction;
        if (newIndex < 0 || newIndex >= _config.Channels.Count)
        {
            return;
        }

        (_config.Channels[index], _config.Channels[newIndex]) = (_config.Channels[newIndex], _config.Channels[index]);
        ConfigService.Save(_config, _currentProfilePath);
        RebuildUi();
        RefreshEmptyChannelPlaceholders();
    }

    private void SetChannelHighlight(Control control, bool highlighted)
    {
        Panel? panel = null;

        if (control is Panel p && control.Tag is ChannelCardRefs)
        {
            panel = p;
        }
        else if (control.Parent is Panel parent && parent.Tag is ChannelCardRefs)
        {
            panel = parent;
        }

        if (panel is not null)
        {
            panel.BackColor = highlighted ? ChannelDropHighlightColor : ChannelCardBackColor;
        }
    }

    private void ChannelCardDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(typeof(DragAppData)) == true ||
            e.Data?.GetDataPresent(typeof(DragChannelData)) == true)
        {
            e.Effect = DragDropEffects.Move;

            if (sender is Control control)
            {
                SetChannelHighlight(control, true);
            }
        }
    }

    private void ChannelCardDragLeave(object? sender, EventArgs e)
    {
        if (sender is Control control)
        {
            SetChannelHighlight(control, false);
        }
    }

    private void ChannelCardDragDrop(object? sender, DragEventArgs e)
    {
        if (sender is Control control)
        {
            SetChannelHighlight(control, false);
        }

        if (e.Data?.GetDataPresent(typeof(DragChannelData)) == true)
        {
            HandleChannelReorderDrop(sender, e);
            return;
        }

        if (e.Data?.GetDataPresent(typeof(DragAppData)) == true)
        {
            ChannelDragDrop(sender, e);
        }
    }

    private void HandleChannelReorderDrop(object? sender, DragEventArgs e)
    {
        if (sender is not Control control)
        {
            return;
        }

        if (e.Data?.GetData(typeof(DragChannelData)) is not DragChannelData dragData)
        {
            return;
        }

        ChannelConfig? targetChannel = null;

        if (control.Tag is ChannelCardRefs refs)
        {
            targetChannel = FindChannelByName(refs.ChannelName);
        }
        else if (control.Parent?.Tag is ChannelCardRefs parentRefs)
        {
            targetChannel = FindChannelByName(parentRefs.ChannelName);
        }

        if (targetChannel is null)
        {
            return;
        }

        var draggedChannel = FindChannelByName(dragData.ChannelName);
        if (draggedChannel is null || ReferenceEquals(draggedChannel, targetChannel))
        {
            return;
        }

        int fromIndex = _config.Channels.FindIndex(c => ReferenceEquals(c, draggedChannel));
        int targetIndex = _config.Channels.FindIndex(c => ReferenceEquals(c, targetChannel));

        if (fromIndex < 0 || targetIndex < 0 || fromIndex == targetIndex)
        {
            return;
        }

        _config.Channels.RemoveAt(fromIndex);
        _config.Channels.Insert(targetIndex, draggedChannel);

        ConfigService.Save(_config, _currentProfilePath);
        RebuildUi();
        RefreshEmptyChannelPlaceholders();
    }

    private void CreateChannel()
    {
        var name = Prompt.ShowDialog("Channel name:", "Create Channel");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        _config.Channels.Add(new ChannelConfig
        {
            Name = name.Trim(),
            VolumePercent = 100,
            Muted = false
        });

        SaveAndRebuild();
    }

    private void SaveAndRebuild()
    {
        ConfigService.Save(_config, _currentProfilePath);
        RebuildUi();
        UpdateProfileStatus();
    }

    private void CommitPendingChannelNameEdits()
    {
        foreach (var refs in _channelCards.Values)
        {
            var channel = FindChannelById(refs.ChannelId);
            if (channel is null)
            {
                continue;
            }

            string newName = string.IsNullOrWhiteSpace(refs.NameBox.Text)
                ? channel.Name
                : refs.NameBox.Text.Trim();

            if (!string.Equals(channel.Name, newName, StringComparison.Ordinal))
            {
                channel.Name = newName;
                refs.ChannelName = newName;
            }
        }
    }

    private void ShowProfileMenu(Control anchor)
    {
        Directory.CreateDirectory(ConfigService.GetConfigDirectory());
        ConfigService.Save(_config, _currentProfilePath);

        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            BackColor = HeaderFooterBackColor,
            ForeColor = NormalLabelColor
        };
        ApplyMenuTheme(menu);

        string currentName = ConfigService.GetProfileName(_currentProfilePath);
        var currentItem = new ToolStripMenuItem($"Current: {currentName}") { Enabled = false };
        menu.Items.Add(currentItem);
        menu.Items.Add(new ToolStripSeparator());

        var selectMenu = new ToolStripMenuItem("Switch Profile");
        foreach (string path in ConfigService.GetProfilePaths())
        {
            string profileName = ConfigService.GetProfileName(path);
            var item = new ToolStripMenuItem(profileName)
            {
                Checked = string.Equals(
                    ConfigService.ResolveProfilePath(path),
                    ConfigService.ResolveProfilePath(_currentProfilePath),
                    StringComparison.OrdinalIgnoreCase)
            };
            item.Click += (_, _) => SwitchProfile(path);
            selectMenu.DropDownItems.Add(item);
        }

        if (selectMenu.DropDownItems.Count == 0)
        {
            selectMenu.DropDownItems.Add(new ToolStripMenuItem("(No profiles yet)") { Enabled = false });
        }

        menu.Items.Add(selectMenu);

        var newProfileItem = new ToolStripMenuItem("New Profile");
        newProfileItem.Click += (_, _) => CreateProfile();
        menu.Items.Add(newProfileItem);

        var duplicateProfileItem = new ToolStripMenuItem("Duplicate Profile");
        duplicateProfileItem.Click += (_, _) => DuplicateProfile();
        menu.Items.Add(duplicateProfileItem);

        var renameProfileItem = new ToolStripMenuItem("Rename Profile");
        renameProfileItem.Click += (_, _) => RenameProfile();
        menu.Items.Add(renameProfileItem);

        var deleteProfileItem = new ToolStripMenuItem("Delete Profile");
        deleteProfileItem.Enabled = ConfigService.GetProfilePaths().Count > 1;
        deleteProfileItem.Click += (_, _) => DeleteProfile();
        menu.Items.Add(deleteProfileItem);

        menu.Items.Add(new ToolStripSeparator());

        var scenesMenu = new ToolStripMenuItem("Scenes");

        var saveSceneItem = new ToolStripMenuItem("Save Current Scene");
        saveSceneItem.Click += (_, _) => SaveCurrentScene();
        scenesMenu.DropDownItems.Add(saveSceneItem);

        var applySceneMenu = new ToolStripMenuItem("Apply Scene");
        foreach (var scene in _config.Scenes.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            var item = new ToolStripMenuItem(scene.Name);
            item.Click += (_, _) => ApplyScene(scene);
            applySceneMenu.DropDownItems.Add(item);
        }
        if (applySceneMenu.DropDownItems.Count == 0)
        {
            applySceneMenu.DropDownItems.Add(new ToolStripMenuItem("(No scenes yet)") { Enabled = false });
        }
        scenesMenu.DropDownItems.Add(applySceneMenu);

        var deleteSceneMenu = new ToolStripMenuItem("Delete Scene");
        foreach (var scene in _config.Scenes.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            var item = new ToolStripMenuItem(scene.Name);
            item.Click += (_, _) => DeleteScene(scene);
            deleteSceneMenu.DropDownItems.Add(item);
        }
        if (deleteSceneMenu.DropDownItems.Count == 0)
        {
            deleteSceneMenu.DropDownItems.Add(new ToolStripMenuItem("(No scenes yet)") { Enabled = false });
        }
        scenesMenu.DropDownItems.Add(deleteSceneMenu);

        menu.Items.Add(scenesMenu);

        menu.Items.Add(new ToolStripSeparator());

        var browseItem = new ToolStripMenuItem("Browse Profiles...");
        browseItem.Click += (_, _) => SelectProfile();
        menu.Items.Add(browseItem);

        var openFolderItem = new ToolStripMenuItem("Open Profiles Folder");
        openFolderItem.Click += (_, _) => OpenProfilesFolder();
        menu.Items.Add(openFolderItem);

        menu.Items.Add(new ToolStripSeparator());

        var hotkeySettingsItem = new ToolStripMenuItem("Hotkey Settings...");
        hotkeySettingsItem.Click += (_, _) => ShowHotkeySettings();
        menu.Items.Add(hotkeySettingsItem);

        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private void ApplyMenuTheme(ToolStrip toolStrip)
    {
        toolStrip.Renderer = DarkMenuRenderer;
        toolStrip.BackColor = HeaderFooterBackColor;
        toolStrip.ForeColor = NormalLabelColor;

        foreach (ToolStripItem item in toolStrip.Items)
        {
            item.BackColor = HeaderFooterBackColor;
            item.ForeColor = NormalLabelColor;

            if (item is ToolStripMenuItem menuItem)
            {
                menuItem.DropDownOpening -= HandleMenuDropDownOpening;
                menuItem.DropDownOpening += HandleMenuDropDownOpening;

                if (menuItem.HasDropDownItems)
                {
                    ApplyMenuTheme(menuItem.DropDown);
                }
            }
        }
    }

    private void HandleMenuDropDownOpening(object? sender, EventArgs e)
    {
        if (sender is ToolStripMenuItem menuItem)
        {
            ApplyMenuTheme(menuItem.DropDown);
        }
    }

    private void SelectProfile()
    {
        Directory.CreateDirectory(ConfigService.GetConfigDirectory());

        using var dialog = new OpenFileDialog
        {
            Title = "Select Profile",
            InitialDirectory = ConfigService.GetConfigDirectory(),
            Filter = "JSON Profiles (*.json)|*.json|All Files (*.*)|*.*",
            FileName = Path.GetFileName(_currentProfilePath),
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        SwitchProfile(dialog.FileName);
    }

    private void UpdateProfileStatus()
    {
        if (_statusLabel.IsDisposed)
        {
            return;
        }

        string profileName = Path.GetFileNameWithoutExtension(_currentProfilePath);
        if (string.IsNullOrWhiteSpace(profileName))
        {
            profileName = "config";
        }

        RefreshProfilePanel();
        UpdateStatusLabel();
    }

    private void SwitchProfile(string path)
    {
        string selectedPath = ConfigService.ResolveProfilePath(path);
        if (string.Equals(selectedPath, _currentProfilePath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ConfigService.Save(_config, _currentProfilePath);
        _currentProfilePath = selectedPath;
        _config = ConfigService.Load(_currentProfilePath);
        SaveUiState();
        RebuildUi();
        UpdateProfileStatus();
        _statusLabel.Text = $"Profile loaded: {ConfigService.GetProfileName(_currentProfilePath)}";
    }

    private void CreateProfile()
    {
        string profileName = Prompt.ShowDialog("New profile name:", "Create Profile");
        if (string.IsNullOrWhiteSpace(profileName))
        {
            return;
        }

        string profilePath = ConfigService.GetUniqueProfilePath(profileName);
        ConfigService.Save(new MixerConfig(), profilePath);
        SwitchProfile(profilePath);
    }

    private void DuplicateProfile()
    {
        string suggestedName = $"{ConfigService.GetProfileName(_currentProfilePath)} Copy";
        string profileName = Prompt.ShowDialog("Duplicate profile as:", "Duplicate Profile", suggestedName);
        if (string.IsNullOrWhiteSpace(profileName))
        {
            return;
        }

        string profilePath = ConfigService.GetUniqueProfilePath(profileName);
        ConfigService.Save(_config, profilePath);
        SwitchProfile(profilePath);
    }

    private void RenameProfile()
    {
        string currentName = ConfigService.GetProfileName(_currentProfilePath);
        string profileName = Prompt.ShowDialog("Rename profile:", "Rename Profile", currentName);
        if (string.IsNullOrWhiteSpace(profileName))
        {
            return;
        }

        string targetPath = ConfigService.GetProfilePath(profileName);
        if (string.Equals(targetPath, _currentProfilePath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (File.Exists(targetPath))
        {
            MessageBox.Show($"A profile named '{ConfigService.GetProfileName(targetPath)}' already exists.", "Rename Profile");
            return;
        }

        ConfigService.Save(_config, _currentProfilePath);
        File.Move(_currentProfilePath, targetPath);
        _currentProfilePath = targetPath;
        SaveUiState();
        UpdateProfileStatus();
        _statusLabel.Text = $"Profile renamed: {ConfigService.GetProfileName(_currentProfilePath)}";
    }

    private void DeleteProfile()
    {
        var profilePaths = ConfigService.GetProfilePaths();
        if (profilePaths.Count <= 1)
        {
            MessageBox.Show("Create another profile before deleting the current one.", "Delete Profile");
            return;
        }

        string currentName = ConfigService.GetProfileName(_currentProfilePath);
        if (!DarkConfirmDialog.ShowDialog(
                this,
                "Delete Profile",
                $"Delete profile '{currentName}'?",
                confirmText: "Delete",
                destructive: true))
        {
            return;
        }

        string? fallbackPath = profilePaths.FirstOrDefault(path =>
            !string.Equals(ConfigService.ResolveProfilePath(path), ConfigService.ResolveProfilePath(_currentProfilePath), StringComparison.OrdinalIgnoreCase));

        if (fallbackPath is null)
        {
            return;
        }

        string deletedPath = _currentProfilePath;
        SwitchProfile(fallbackPath);
        File.Delete(deletedPath);
        _statusLabel.Text = $"Deleted profile: {currentName}";
    }

    private void OpenProfilesFolder()
    {
        Directory.CreateDirectory(ConfigService.GetConfigDirectory());
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = ConfigService.GetConfigDirectory(),
            UseShellExecute = true
        });
    }

    private void SaveCurrentScene()
    {
        string suggestedName = $"Scene {_config.Scenes.Count + 1}";
        string sceneName = Prompt.ShowDialog("Scene name:", "Save Current Scene", suggestedName);
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            return;
        }

        string trimmedName = sceneName.Trim();
        var existing = _config.Scenes.FirstOrDefault(scene => string.Equals(scene.Name, trimmedName, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (!DarkConfirmDialog.ShowDialog(
                    this,
                    "Save Current Scene",
                    $"Overwrite scene '{existing.Name}'?",
                    confirmText: "Overwrite"))
            {
                return;
            }

            existing.Channels = CaptureSceneChannels();
        }
        else
        {
            _config.Scenes.Add(new MixScene
            {
                Name = trimmedName,
                Channels = CaptureSceneChannels()
            });
        }

        ConfigService.Save(_config, _currentProfilePath);
        RefreshProfilePanel();
        UpdateStatusLabel($"Scene saved: {trimmedName}");
    }

    private List<ChannelSceneState> CaptureSceneChannels()
    {
        return _config.Channels.Select(channel => new ChannelSceneState
        {
            ChannelId = channel.Id,
            VolumePercent = channel.VolumePercent,
            Muted = channel.Muted,
            Apps = channel.Apps.Select(app => new AppSceneState
            {
                ProcessName = app.ProcessName,
                VolumePercent = app.VolumePercent,
                Muted = app.Muted
            }).ToList()
        }).ToList();
    }

    private void ApplyScene(MixScene scene)
    {
        foreach (var sceneChannel in scene.Channels)
        {
            var channel = FindChannelById(sceneChannel.ChannelId);
            if (channel is null)
            {
                continue;
            }

            channel.VolumePercent = Math.Clamp(sceneChannel.VolumePercent, 0, 100);
            channel.Muted = sceneChannel.Muted;

            foreach (var sceneApp in sceneChannel.Apps)
            {
                var app = channel.Apps.FirstOrDefault(x => string.Equals(x.ProcessName, sceneApp.ProcessName, StringComparison.OrdinalIgnoreCase));
                if (app is null)
                {
                    continue;
                }

                app.VolumePercent = Math.Clamp(sceneApp.VolumePercent, 0, 100);
                app.Muted = sceneApp.Muted;
            }
        }

        _soloChannelId = null;
        _lastAppliedSceneName = scene.Name;
        ConfigService.Save(_config, _currentProfilePath);
        ApplySavedVolumesToActiveSessions();
        RefreshUiInPlace();
        RefreshProfilePanel();
        UpdateStatusLabel($"Scene applied: {scene.Name}");
    }

    private void DeleteScene(MixScene scene)
    {
        if (!DarkConfirmDialog.ShowDialog(
                this,
                "Delete Scene",
                $"Delete scene '{scene.Name}'?",
                confirmText: "Delete",
                destructive: true))
        {
            return;
        }

        _config.Scenes.Remove(scene);
        if (string.Equals(_lastAppliedSceneName, scene.Name, StringComparison.OrdinalIgnoreCase))
        {
            _lastAppliedSceneName = null;
        }
        ConfigService.Save(_config, _currentProfilePath);
        RefreshProfilePanel();
        UpdateStatusLabel($"Scene deleted: {scene.Name}");
    }

    private void ShowLearnAliasMenu(Control anchor, AppSessionInfo session)
    {
        var assignments = _config.Channels
            .SelectMany(channel => channel.Apps.Select(app => new { Channel = channel, App = app }))
            .OrderBy(x => x.Channel.Name)
            .ThenBy(x => string.IsNullOrWhiteSpace(x.App.DisplayName) ? x.App.ProcessName : x.App.DisplayName)
            .ToList();

        if (assignments.Count == 0)
        {
            MessageBox.Show("Create a channel assignment first, then you can teach aliases from unassigned apps.", "Learn Alias");
            return;
        }

        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            BackColor = HeaderFooterBackColor,
            ForeColor = NormalLabelColor
        };

        var titleItem = new ToolStripMenuItem($"Learn alias for {session.ProcessName}") { Enabled = false };
        menu.Items.Add(titleItem);
        menu.Items.Add(new ToolStripSeparator());

        foreach (var group in assignments.GroupBy(x => x.Channel.Name))
        {
            var channelItem = new ToolStripMenuItem(group.Key);
            foreach (var item in group)
            {
                string appName = string.IsNullOrWhiteSpace(item.App.DisplayName) ? item.App.ProcessName : item.App.DisplayName;
                var appItem = new ToolStripMenuItem(appName);
                appItem.Click += (_, _) => LearnAlias(item.Channel, item.App, session);
                channelItem.DropDownItems.Add(appItem);
            }

            menu.Items.Add(channelItem);
        }

        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private void LearnAlias(ChannelConfig channel, AppAssignment assignment, AppSessionInfo session)
    {
        if (string.Equals(assignment.ProcessName, session.ProcessName, StringComparison.OrdinalIgnoreCase) ||
            assignment.MatchAliases.Any(alias => string.Equals(alias, session.ProcessName, StringComparison.OrdinalIgnoreCase)))
        {
            UpdateStatusLabel($"Alias already known for {session.ProcessName}");
            return;
        }

        assignment.MatchAliases.Add(session.ProcessName);
        assignment.MatchAliases = assignment.MatchAliases
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ConfigService.Save(_config, _currentProfilePath);
        RefreshUiInPlace();
        UpdateStatusLabel($"Learned alias {session.ProcessName} for {channel.Name} > {assignment.DisplayName}");
    }

    private void ShowAliasEditor(ChannelConfig channel, AppAssignment assignment)
    {
        using var editor = new Form
        {
            Width = 430,
            Height = 360,
            Text = $"Aliases - {channel.Name}",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            BackColor = Color.FromArgb(40, 44, 52),
            ForeColor = NormalLabelColor
        };

        string appName = string.IsNullOrWhiteSpace(assignment.DisplayName) ? assignment.ProcessName : assignment.DisplayName;
        var title = new Label
        {
            Left = 14,
            Top = 14,
            Width = 388,
            Height = 24,
            Text = $"Manage aliases for {appName}",
            ForeColor = NormalLabelColor
        };

        var listBox = new ListBox
        {
            Left = 14,
            Top = 46,
            Width = 388,
            Height = 188,
            BackColor = TextBoxBackColor,
            ForeColor = TextBoxTextColor,
            BorderStyle = BorderStyle.FixedSingle
        };

        void RefreshAliasList()
        {
            listBox.Items.Clear();
            foreach (var alias in assignment.MatchAliases.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                listBox.Items.Add(alias);
            }
        }

        var addButton = new RoundedButton
        {
            Left = 14,
            Top = 246,
            Width = 96,
            Height = 36,
            Text = "Add Alias"
        };
        StyleButton(addButton);
        addButton.Click += (_, _) =>
        {
            string alias = Prompt.ShowDialog("Alias process/session name:", "Add Alias");
            if (string.IsNullOrWhiteSpace(alias))
            {
                return;
            }

            alias = alias.Trim();
            if (string.Equals(alias, assignment.ProcessName, StringComparison.OrdinalIgnoreCase) ||
                assignment.MatchAliases.Any(existing => string.Equals(existing, alias, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show("That alias already exists for this app.", "Add Alias");
                return;
            }

            assignment.MatchAliases.Add(alias);
            assignment.MatchAliases = assignment.MatchAliases
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            RefreshAliasList();
        };

        var removeButton = new RoundedButton
        {
            Left = 120,
            Top = 246,
            Width = 116,
            Height = 36,
            Text = "Remove Alias"
        };
        StyleButton(removeButton);
        removeButton.Click += (_, _) =>
        {
            if (listBox.SelectedItem is not string alias)
            {
                return;
            }

            assignment.MatchAliases.RemoveAll(existing => string.Equals(existing, alias, StringComparison.OrdinalIgnoreCase));
            RefreshAliasList();
        };

        var closeButton = new RoundedButton
        {
            Left = 306,
            Top = 246,
            Width = 96,
            Height = 36,
            Text = "Done",
            DialogResult = DialogResult.OK
        };
        StyleButton(closeButton);

        editor.Controls.Add(title);
        editor.Controls.Add(listBox);
        editor.Controls.Add(addButton);
        editor.Controls.Add(removeButton);
        editor.Controls.Add(closeButton);
        editor.AcceptButton = closeButton;

        RefreshAliasList();
        if (editor.ShowDialog(this) == DialogResult.OK)
        {
            ConfigService.Save(_config, _currentProfilePath);
            RefreshUiInPlace();
            UpdateStatusLabel($"Updated aliases for {channel.Name} > {appName}");
        }
    }

    private void ShowHotkeySettings()
    {
        var initialSettings = new HotkeySettingsResult(
            _uiState.GlobalHotkeysEnabled,
            NormalizeHotkeyVolumeStep(_uiState.HotkeyVolumeStep),
            NormalizeActionKey(_uiState.HotkeyVolumeUpKey, Keys.Up),
            NormalizeActionKey(_uiState.HotkeyVolumeDownKey, Keys.Down),
            NormalizeActionKey(_uiState.HotkeyMuteKey, Keys.M),
            NormalizeActionKey(_uiState.HotkeySoloKey, Keys.S),
            NormalizeActionKey(_uiState.HotkeyPreviousSceneKey, Keys.PageUp),
            NormalizeActionKey(_uiState.HotkeyNextSceneKey, Keys.PageDown));

        _suspendHotkeyHandling = true;
        try
        {
            if (!HotkeySettingsDialog.ShowDialog(this, initialSettings, out var result))
            {
                return;
            }

            _uiState.GlobalHotkeysEnabled = result.GlobalHotkeysEnabled;
            _uiState.HotkeyVolumeStep = NormalizeHotkeyVolumeStep(result.VolumeStep);
            _uiState.HotkeyVolumeUpKey = NormalizeActionKey(result.VolumeUpKey, Keys.Up);
            _uiState.HotkeyVolumeDownKey = NormalizeActionKey(result.VolumeDownKey, Keys.Down);
            _uiState.HotkeyMuteKey = NormalizeActionKey(result.MuteKey, Keys.M);
            _uiState.HotkeySoloKey = NormalizeActionKey(result.SoloKey, Keys.S);
            _uiState.HotkeyPreviousSceneKey = NormalizeActionKey(result.PreviousSceneKey, Keys.PageUp);
            _uiState.HotkeyNextSceneKey = NormalizeActionKey(result.NextSceneKey, Keys.PageDown);
            SaveUiState();
        }
        finally
        {
            _suspendHotkeyHandling = false;
            SyncKeyboardHookState();
        }
        UpdateStatusLabel($"Hotkeys updated: {GetChannelHotkeyActionHint()} | Scenes {GetSceneHotkeyActionHint()} | step {_uiState.HotkeyVolumeStep}% | Global {(_uiState.GlobalHotkeysEnabled ? "on" : "off")}");
    }

    private void BeginHotkeyAssignment(ChannelConfig channel)
    {
        _pendingHotkeyChannelId = channel.Id;
        _activeHotkeyChannelId = null;
        _heldSelectorKeys.Clear();
        _heldSelectorOrder.Clear();
        UpdateHotkeyButtons();
        _statusLabel.Text = $"Press a key to assign to {channel.Name}. Esc cancels.";
    }

    private void UpdateHotkeyButtons()
    {
        foreach (var channel in _config.Channels)
        {
            if (_channelCards.TryGetValue(channel.Id, out var refs))
            {
                refs.HotkeyButton.Text = GetHotkeyButtonText(channel);
            }
        }

        UpdateStatusLabel();
    }

    private string GetHotkeyButtonText(ChannelConfig channel)
    {
        if (string.Equals(channel.Id, _pendingHotkeyChannelId, StringComparison.Ordinal))
        {
            return "Press Key";
        }

        return channel.Hotkey == Keys.None
            ? "Assign Key"
            : $"Key: {FormatHotkey(channel.Hotkey)}";
    }

    public static string FormatHotkey(Keys key)
    {
        if (key is >= Keys.D0 and <= Keys.D9)
        {
            return ((char)('0' + (key - Keys.D0))).ToString();
        }

        return key.ToString();
    }

    private void RebuildUi()
    {
        _rebuilding = true;

        _unassignedPanel.SuspendLayout();
        _channelsPanel.SuspendLayout();

        try
        {
            _unassignedPanel.Controls.Clear();
            _channelsPanel.Controls.Clear();
            _unassignedAppCards.Clear();
            _channelCards.Clear();

            foreach (var channel in _config.Channels)
            {
                var control = CreateChannelCard(channel);
                _channelsPanel.Controls.Add(control);

                if (control.Tag is ChannelCardRefs channelRefs)
                {
                    _channelCards[channel.Id] = channelRefs;
                }
            }

            var assignedProcesses = new HashSet<string>(
                _config.Channels.SelectMany(c => c.Apps).SelectMany(GetAssignmentMatchKeys),
                StringComparer.OrdinalIgnoreCase);

            int unassignedWidth = Math.Max(280, _unassignedPanel.ClientSize.Width - 24);

            foreach (var session in _activeSessions.Values
                         .Where(x => !assignedProcesses.Contains(x.ProcessName))
                         .OrderBy(x => x.DisplayName))
            {
                var overrideState = GetUnassignedAppOverride(session);
                var control = CreateAppCard(
                    null,
                    new AppAssignment
                    {
                        ProcessName = session.ProcessName,
                        DisplayName = session.DisplayName,
                        VolumePercent = overrideState?.VolumePercent ?? (int)Math.Round(session.Volume * 100),
                        Muted = overrideState?.Muted ?? session.Muted
                    },
                    true,
                    session,
                    unassignedWidth);

                _unassignedPanel.Controls.Add(control);

                if (control.Tag is AppCardRefs appRefs)
                {
                    _unassignedAppCards[session.ProcessName] = appRefs;
                }
            }
        }
        finally
        {
            _unassignedPanel.ResumeLayout();
            _channelsPanel.ResumeLayout();
            _rebuilding = false;
        }
    }

    private void RefreshEmptyChannelPlaceholders()
    {
        foreach (var channel in _config.Channels)
        {
            if (_channelCards.TryGetValue(channel.Id, out var refs))
            {
                UpdateChannelPlaceholder(channel, refs);
            }
        }
    }

    private void UpdateChannelPlaceholder(ChannelConfig channel, ChannelCardRefs refs)
    {
        if (channel.IsCollapsed)
        {
            if (refs.PlaceholderLabel is not null && refs.AppsPanel.Controls.Contains(refs.PlaceholderLabel))
            {
                refs.AppsPanel.Controls.Remove(refs.PlaceholderLabel);
            }

            return;
        }

        int availableWidth = Math.Max(220, refs.AppsPanel.DisplayRectangle.Width - refs.AppsPanel.Padding.Horizontal - 8);
        int placeholderHeight = PlaceholderHeight;

        if (channel.Apps.Count == 0)
        {
            if (refs.PlaceholderLabel is null || refs.PlaceholderLabel.IsDisposed)
            {
                var placeholder = new Label
                {
                    AutoSize = false,
                    Width = availableWidth,
                    Height = placeholderHeight,
                    Text = "Drag apps here to assign them to this channel.",
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = DimmedLabelColor,
                    BorderStyle = BorderStyle.FixedSingle,
                    BackColor = SubPanelBackColor,
                    Margin = new Padding(3)
                };

                refs.PlaceholderLabel = placeholder;
                refs.AppsPanel.Controls.Add(placeholder);
            }
            else
            {
                refs.PlaceholderLabel.Width = availableWidth;
                refs.PlaceholderLabel.Height = placeholderHeight;

                if (!refs.AppsPanel.Controls.Contains(refs.PlaceholderLabel))
                {
                    refs.AppsPanel.Controls.Add(refs.PlaceholderLabel);
                }
            }
        }
        else
        {
            if (refs.PlaceholderLabel is not null && refs.AppsPanel.Controls.Contains(refs.PlaceholderLabel))
            {
                refs.AppsPanel.Controls.Remove(refs.PlaceholderLabel);
            }
        }
    }

    private void ApplyAppCardTheme(AppCardRefs refs, ChannelConfig? channel, bool isActive, bool isMuted)
    {
        if (isMuted)
        {
            refs.Panel.BackColor = MutedCardBackColor;
            refs.Panel.BorderColor = MutedBorderColor;
            refs.StatusLabel.ForeColor = MutedStatusColor;
            refs.TitleLabel.ForeColor = NormalLabelColor;
            refs.SliderLabel.ForeColor = MutedStatusColor;
            refs.Meter.IsMuted = true;
            refs.Slider.Enabled = false;
            refs.ActionButton.Enabled = true;
            refs.ActionButton.ForeColor = DimmedLabelColor;
            refs.MuteButton.ForeColor = MutedStatusColor;
        }
        else if (isActive)
        {
            refs.Panel.BackColor = ActiveCardBackColor;
            refs.Panel.BorderColor = ActiveBorderColor;
            refs.StatusLabel.ForeColor = ActiveStatusColor;
            refs.TitleLabel.ForeColor = NormalLabelColor;
            refs.SliderLabel.ForeColor = NormalLabelColor;
            refs.Meter.IsMuted = false;
            refs.Slider.Enabled = true;
            refs.ActionButton.Enabled = true;
            refs.ActionButton.ForeColor = NormalLabelColor;
            refs.MuteButton.ForeColor = NormalLabelColor;
        }
        else
        {
            refs.Panel.BackColor = InactiveCardBackColor;
            refs.Panel.BorderColor = CardBorderColor;
            refs.StatusLabel.ForeColor = InactiveStatusColor;
            refs.TitleLabel.ForeColor = DimmedLabelColor;
            refs.SliderLabel.ForeColor = DimmedLabelColor;
            refs.Meter.IsMuted = false;
            refs.Slider.Enabled = true;
            refs.ActionButton.Enabled = true;
            refs.ActionButton.ForeColor = DimmedLabelColor;
            refs.MuteButton.ForeColor = NormalLabelColor;
        }

        StyleButton(refs.MuteButton);
        StyleButton(refs.ActionButton);
    }

    private void ApplyChannelTheme(ChannelCardRefs refs, ChannelConfig channel, bool isMuted, bool hasAnyActiveApps)
    {
        bool isHotkeyActive = string.Equals(refs.ChannelId, _activeHotkeyChannelId, StringComparison.Ordinal);
        bool isSoloActive = string.Equals(refs.ChannelId, _soloChannelId, StringComparison.Ordinal);

        StyleButton(refs.MuteButton);
        StyleButton(refs.SoloButton);
        StyleButton(refs.CollapseButton);
        StyleButton(refs.UpButton);
        StyleButton(refs.DownButton);
        StyleButton(refs.DeleteButton);
        StyleButton(refs.HotkeyButton);

        refs.SoloButton.BackColor = ButtonBackColor;
        refs.SoloButton.FlatAppearance.BorderColor = ButtonBorderColor;
        refs.SoloButton.ForeColor = NormalLabelColor;
        refs.MuteButton.BackColor = ButtonBackColor;
        refs.MuteButton.FlatAppearance.BorderColor = ButtonBorderColor;
        refs.HotkeyButton.BackColor = Color.FromArgb(66, 72, 82);
        refs.HotkeyButton.FlatAppearance.BorderColor = Color.FromArgb(112, 122, 136);
        refs.DeleteButton.BackColor = Color.FromArgb(56, 61, 70);
        refs.DeleteButton.FlatAppearance.BorderColor = Color.FromArgb(108, 116, 128);
        refs.CollapseButton.BackColor = Color.FromArgb(54, 60, 69);
        refs.UpButton.BackColor = ButtonBackColor;
        refs.DownButton.BackColor = ButtonBackColor;
        refs.DragHandle.BackColor = DragHandleBackColor;
        refs.NameBox.BackColor = TextBoxBackColor;

        if (isMuted)
        {
            refs.OuterPanel.BackColor = MutedCardBackColor;
            refs.OuterPanel.BorderColor = MutedBorderColor;
            refs.Meter.IsMuted = true;
            refs.NameBox.ForeColor = MutedStatusColor;
            refs.SliderLabel.ForeColor = MutedStatusColor;
            refs.Slider.Enabled = false;
            refs.MuteButton.ForeColor = MutedAccentTextColor;
            refs.MuteButton.BackColor = MutedButtonBackColor;
            refs.MuteButton.FlatAppearance.BorderColor = MutedBorderColor;
            refs.UpButton.ForeColor = DimmedLabelColor;
            refs.DownButton.ForeColor = DimmedLabelColor;
            refs.DeleteButton.ForeColor = DimmedLabelColor;
            refs.DragHandle.ForeColor = DimmedLabelColor;
            refs.HotkeyButton.ForeColor = MutedStatusColor;
        }
        else if (hasAnyActiveApps)
        {
            refs.OuterPanel.BackColor = ActiveCardBackColor;
            refs.OuterPanel.BorderColor = ActiveBorderColor;
            refs.Meter.IsMuted = false;
            refs.NameBox.ForeColor = NormalLabelColor;
            refs.SliderLabel.ForeColor = NormalLabelColor;
            refs.Slider.Enabled = true;
            refs.MuteButton.ForeColor = NormalLabelColor;
            refs.UpButton.ForeColor = NormalLabelColor;
            refs.DownButton.ForeColor = NormalLabelColor;
            refs.DeleteButton.ForeColor = NormalLabelColor;
            refs.DragHandle.ForeColor = NormalLabelColor;
            refs.HotkeyButton.ForeColor = NormalLabelColor;
        }
        else
        {
            refs.OuterPanel.BackColor = ChannelCardBackColor;
            refs.OuterPanel.BorderColor = CardBorderColor;
            refs.Meter.IsMuted = false;
            refs.NameBox.ForeColor = NormalLabelColor;
            refs.SliderLabel.ForeColor = NormalLabelColor;
            refs.Slider.Enabled = true;
            refs.MuteButton.ForeColor = NormalLabelColor;
            refs.UpButton.ForeColor = NormalLabelColor;
            refs.DownButton.ForeColor = NormalLabelColor;
            refs.DeleteButton.ForeColor = NormalLabelColor;
            refs.DragHandle.ForeColor = NormalLabelColor;
            refs.HotkeyButton.ForeColor = DimmedLabelColor;
        }

        if (isHotkeyActive)
        {
            refs.OuterPanel.BorderColor = HotkeyBorderColor;
            refs.OuterPanel.BackColor = HotkeyGlowBackColor;
            refs.HotkeyButton.BackColor = HotkeyButtonBackColor;
            refs.HotkeyButton.FlatAppearance.BorderColor = HotkeyBorderColor;
            refs.HotkeyButton.ForeColor = NormalLabelColor;
        }

        if (isSoloActive)
        {
            refs.OuterPanel.BorderColor = SoloBorderColor;
            refs.SoloButton.BackColor = SoloButtonBackColor;
            refs.SoloButton.FlatAppearance.BorderColor = SoloBorderColor;
            refs.SoloButton.ForeColor = SoloAccentTextColor;
        }
    }

    private Control CreateChannelCard(ChannelConfig channel)
    {
        int outerWidth = Math.Max(340, _channelsPanel.ClientSize.Width - 24);
        int cardHeight = GetChannelCardHeight(channel);

        var outer = new RoundedPanel
        {
            Width = outerWidth,
            Height = cardHeight,
            BackColor = ChannelCardBackColor,
            Padding = new Padding(8),
            Margin = new Padding(3, 3, 3, 8),
            AllowDrop = true,
            CornerRadius = 14,
            BorderColor = CardBorderColor,
            BorderThickness = 1
        };

        var headerRow = new Panel
        {
            Left = 8,
            Top = 8,
            Width = outer.Width - 16,
            Height = ChannelHeaderHeight,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Color.Transparent
        };

        var dragHandle = new Label
        {
            Text = "↕",
            Width = 24,
            Height = 24,
            Left = 6,
            Top = 5,
            TextAlign = ContentAlignment.MiddleCenter,
            Cursor = Cursors.SizeAll,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = DragHandleBackColor,
            ForeColor = NormalLabelColor
        };
        dragHandle.Text = string.Empty;
        ApplyLabelIcon(dragHandle, UiIconKind.Grip);
        dragHandle.MouseDown += (_, mouseArgs) =>
        {
            if (mouseArgs.Button == MouseButtons.Left)
            {
                outer.DoDragDrop(new DragChannelData(channel.Name), DragDropEffects.Move);
            }
        };

        var upButton = new RoundedButton
        {
            Text = "↑",
            Width = 32,
            Height = 32,
            Left = 38,
            Top = 1
        };
        StyleButton(upButton);
        upButton.Text = string.Empty;
        ApplyButtonIcon(upButton, UiIconKind.ChevronUp, iconOnly: true);
        upButton.Click += (_, _) => MoveChannel(channel, -1);

        var downButton = new RoundedButton
        {
            Text = "↓",
            Width = 32,
            Height = 32,
            Left = 74,
            Top = 1
        };
        StyleButton(downButton);
        downButton.Text = string.Empty;
        ApplyButtonIcon(downButton, UiIconKind.ChevronDown, iconOnly: true);
        downButton.Click += (_, _) => MoveChannel(channel, 1);

        var collapseButton = new RoundedButton
        {
            Width = 32,
            Height = 32,
            Left = 110,
            Top = 1
        };
        StyleButton(collapseButton);
        collapseButton.BackColor = Color.FromArgb(54, 60, 69);
        ApplyButtonIcon(collapseButton, channel.IsCollapsed ? UiIconKind.ChevronRight : UiIconKind.Minus, iconOnly: true);
        collapseButton.Click += (_, _) =>
        {
            channel.IsCollapsed = !channel.IsCollapsed;
            SaveAndRebuild();
        };
        _toolTip.SetToolTip(collapseButton, channel.IsCollapsed ? "Expand Channel" : "Collapse Channel");
        _toolTip.SetToolTip(upButton, "Move Up");
        _toolTip.SetToolTip(downButton, "Move Down");
        _toolTip.SetToolTip(dragHandle, "Drag to Reorder");

        var nameBox = new TextBox
        {
            Text = channel.Name,
            Left = 154,
            Top = 2,
            Width = Math.Max(100, headerRow.Width - 370),
            Height = 30,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        StyleTextBox(nameBox);

        string lastCommittedName = channel.Name;
        void CommitChannelName(bool persist)
        {
            var newName = string.IsNullOrWhiteSpace(nameBox.Text) ? lastCommittedName : nameBox.Text.Trim();
            if (string.Equals(channel.Name, newName, StringComparison.Ordinal))
            {
                return;
            }

            channel.Name = newName;
            lastCommittedName = newName;
            _lastUserInteractionUtc = DateTime.UtcNow;

            if (outer.Tag is ChannelCardRefs liveRefs)
            {
                liveRefs.ChannelName = newName;
            }

            if (persist)
            {
                ConfigService.Save(_config, _currentProfilePath);
                UpdateProfileStatus();
            }
        }

        nameBox.TextChanged += (_, _) => CommitChannelName(persist: false);
        nameBox.Leave += (_, _) =>
        {
            CommitChannelName(persist: true);
        };

        var deleteButton = new RoundedButton
        {
            Text = "Delete",
            Width = 76,
            Height = 32,
            Left = headerRow.Width - 76,
            Top = 1,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        StyleButton(deleteButton);
        deleteButton.BackColor = Color.FromArgb(56, 61, 70);
        deleteButton.FlatAppearance.BorderColor = Color.FromArgb(108, 116, 128);
        ClearButtonIcon(deleteButton);
        deleteButton.Click += (_, _) =>
        {
            if (DarkConfirmDialog.ShowDialog(
                    this,
                    "Delete Channel",
                    $"Delete channel '{channel.Name}'?",
                    confirmText: "Delete",
                    destructive: true))
            {
                _config.Channels.Remove(channel);
                SaveAndRebuild();
            }
        };

        var hotkeyButton = new RoundedButton
        {
            Text = GetHotkeyButtonText(channel),
            Width = 110,
            Height = 32,
            Left = deleteButton.Left - 118,
            Top = 1,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        StyleButton(hotkeyButton);
        hotkeyButton.BackColor = Color.FromArgb(66, 72, 82);
        hotkeyButton.FlatAppearance.BorderColor = Color.FromArgb(112, 122, 136);
        ClearButtonIcon(hotkeyButton);
        hotkeyButton.Click += (_, _) => BeginHotkeyAssignment(channel);
        _toolTip.SetToolTip(hotkeyButton, "Assign hold key for channel hotkeys");

        headerRow.Controls.Add(dragHandle);
        headerRow.Controls.Add(upButton);
        headerRow.Controls.Add(downButton);
        headerRow.Controls.Add(collapseButton);
        headerRow.Controls.Add(hotkeyButton);
        headerRow.Controls.Add(nameBox);
        headerRow.Controls.Add(deleteButton);

        var controlsRow = new Panel
        {
            Left = 8,
            Top = 48,
            Width = outer.Width - 16,
            Height = ChannelControlsHeight,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Color.Transparent
        };

        var muteButton = new RoundedButton
        {
            Text = channel.Muted ? "Unmute" : "Mute",
            Width = 70,
            Height = 32,
            Left = 0,
            Top = 4
        };
        StyleButton(muteButton);
        muteButton.Click += (_, _) =>
        {
            try
            {
                channel.Muted = !channel.Muted;
                ApplyChannel(channel);
                SaveAndRebuild();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Channel Mute Error");
            }
        };

        var soloButton = new RoundedButton
        {
            Text = string.Equals(channel.Id, _soloChannelId, StringComparison.Ordinal) ? "Unsolo" : "Solo",
            Width = 70,
            Height = 32,
            Left = 76,
            Top = 4
        };
        StyleButton(soloButton);
        soloButton.Click += (_, _) =>
        {
            ToggleSoloChannel(channel);
        };

        var meter = new MeterBar
        {
            Left = 154,
            Top = 0,
            Width = Math.Max(120, controlsRow.Width - 216),
            Height = 6,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        var slider = new DarkSlider
        {
            Left = 154,
            Top = 4,
            Width = Math.Max(120, controlsRow.Width - 216),
            Height = 26,
            Minimum = 0,
            Maximum = 100,
            Value = Math.Clamp(channel.VolumePercent, 0, 100),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            TrackColor = SliderTrackColor,
            FillColor = SliderFillColor,
            ThumbColor = SliderThumbColor,
            DisabledTrackColor = SliderDisabledTrackColor,
            DisabledThumbColor = SliderDisabledThumbColor
        };

        var sliderLabel = new Label
        {
            Text = $"{channel.VolumePercent}%",
            Left = controlsRow.Width - 54,
            Top = 10,
            Width = 50,
            Height = 20,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            ForeColor = NormalLabelColor
        };

        RegisterSliderInteractionEvents(slider);

        slider.Scroll += (_, _) =>
        {
            channel.VolumePercent = slider.Value;
            sliderLabel.Text = $"{slider.Value}%";

            if (!_rebuilding)
            {
                QueueChannelApply(channel);
            }
        };

        slider.MouseUp += (_, _) =>
        {
            _lastUserInteractionUtc = DateTime.UtcNow;
            DispatchPendingAudioApplies();
            ConfigService.Save(_config, _currentProfilePath);
        };

        slider.KeyUp += (_, _) =>
        {
            _lastUserInteractionUtc = DateTime.UtcNow;
            DispatchPendingAudioApplies();
            ConfigService.Save(_config, _currentProfilePath);
        };

        controlsRow.Controls.Add(muteButton);
        controlsRow.Controls.Add(soloButton);
        controlsRow.Controls.Add(meter);
        controlsRow.Controls.Add(slider);
        controlsRow.Controls.Add(sliderLabel);

        var appsPanel = new RoundedFlowLayoutPanel
        {
            Left = 8,
            Top = ChannelAppsTop,
            Width = outer.Width - 16,
            Height = Math.Max(0, outer.Height - ChannelOuterPaddingBottom),
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            AllowDrop = true,
            Padding = new Padding(6),
            Margin = new Padding(0),
            BackColor = SubPanelBackColor,
            CornerRadius = 10,
            BorderColor = Color.FromArgb(70, 76, 86),
            BorderThickness = 1
        };
        appsPanel.Visible = !channel.IsCollapsed;
        DarkModeHelper.TryApplyDarkTheme(appsPanel);

        appsPanel.Tag = channel;
        appsPanel.DragEnter += ChannelCardDragEnter;
        appsPanel.DragLeave += ChannelCardDragLeave;
        appsPanel.DragDrop += ChannelCardDragDrop;

        var appCardRefs = new Dictionary<string, AppCardRefs>(StringComparer.OrdinalIgnoreCase);

        int cardWidth = Math.Max(280, appsPanel.DisplayRectangle.Width - appsPanel.Padding.Horizontal - 6);
        foreach (var app in channel.Apps.OrderBy(x => x.DisplayName))
        {
            var session = FindSessionForAssignment(app);
            var control = CreateAppCard(channel, app, false, session, cardWidth);
            appsPanel.Controls.Add(control);

            if (control.Tag is AppCardRefs createdAppRefs)
            {
                appCardRefs[app.ProcessName] = createdAppRefs;
            }
        }

        outer.Controls.Add(headerRow);
        outer.Controls.Add(controlsRow);
        outer.Controls.Add(appsPanel);

        var refs = new ChannelCardRefs
        {
            OuterPanel = outer,
            DragHandle = dragHandle,
            NameBox = nameBox,
            DeleteButton = deleteButton,
            HotkeyButton = hotkeyButton,
            CollapseButton = collapseButton,
            UpButton = upButton,
            DownButton = downButton,
            MuteButton = muteButton,
            SoloButton = soloButton,
            Meter = meter,
            Slider = slider,
            SliderLabel = sliderLabel,
            AppsPanel = appsPanel,
            ChannelId = channel.Id,
            ChannelName = channel.Name,
            AppCards = appCardRefs
        };

        outer.Tag = refs;
        outer.DragEnter += ChannelCardDragEnter;
        outer.DragLeave += ChannelCardDragLeave;
        outer.DragDrop += ChannelCardDragDrop;

        refs.UpButton.Enabled = GetChannelIndex(channel) > 0;
        refs.DownButton.Enabled = GetChannelIndex(channel) < _config.Channels.Count - 1;

        bool hasAnyActiveApps = channel.Apps.Any(app =>
            FindSessionForAssignment(app) is not null);

        ApplyChannelTheme(refs, channel, channel.Muted, hasAnyActiveApps);
        UpdateChannelPlaceholder(channel, refs);

        return outer;
    }

    private Control CreateAppCard(
        ChannelConfig? channel,
        AppAssignment app,
        bool isUnassigned,
        AppSessionInfo? activeSession,
        int cardWidth)
    {
        int cardButtonHeight = 34;
        int cardButtonTop = 58;

        var panel = new RoundedPanel
        {
            Width = cardWidth,
            Height = isUnassigned ? UnassignedAppCardHeight : AppCardHeight,
            BackColor = activeSession is null ? InactiveCardBackColor : ChannelCardBackColor,
            Margin = new Padding(2, 4, 2, 4),
            CornerRadius = 12,
            BorderColor = CardBorderColor,
            BorderThickness = 1
        };

        panel.MouseDown += StartDragFromControl;
        panel.AccessibleDescription = app.ProcessName;

        var iconBox = new PictureBox
        {
            Left = 10,
            Top = 9,
            Width = 18,
            Height = 18,
            SizeMode = PictureBoxSizeMode.CenterImage,
            BackColor = Color.Transparent,
            Image = GetAppIcon(activeSession, app.ProcessName)
        };
        iconBox.MouseDown += StartDragFromControl;

        var title = new Label
        {
            Text = GetFriendlyAppTitle(app, activeSession),
            Left = 34,
            Top = 8,
            Width = cardWidth - 44,
            Height = 22,
            Font = new Font(Font, FontStyle.Bold),
            AutoEllipsis = true,
            ForeColor = NormalLabelColor
        };
        title.MouseDown += StartDragFromControl;

        var status = new Label
        {
            Text = activeSession is null ? $"Inactive ({app.ProcessName})" : $"Active ({app.ProcessName})",
            Left = 34,
            Top = 30,
            Width = cardWidth - 44,
            Height = 20,
            ForeColor = InactiveStatusColor,
            AutoEllipsis = true
        };
        status.MouseDown += StartDragFromControl;

        var muteButton = new RoundedButton
        {
            Width = 70,
            Height = cardButtonHeight,
            Left = 10,
            Top = cardButtonTop,
            Text = app.Muted ? "Unmute" : "Mute"
        };
        StyleButton(muteButton);

        int actionButtonWidth = isUnassigned ? 74 : 34;
        int sliderWidth = Math.Max(80, cardWidth - 235);

        var meter = new MeterBar
        {
            Left = 90,
            Top = 56,
            Width = sliderWidth,
            Height = 6
        };

        var slider = new DarkSlider
        {
            Left = 90,
            Top = 60,
            Width = sliderWidth,
            Height = 26,
            Minimum = 0,
            Maximum = 100,
            Value = Math.Clamp(app.VolumePercent, 0, 100),
            TrackColor = SliderTrackColor,
            FillColor = SliderFillColor,
            ThumbColor = SliderThumbColor,
            DisabledTrackColor = SliderDisabledTrackColor,
            DisabledThumbColor = SliderDisabledThumbColor
        };

        var sliderLabel = new Label
        {
            Left = slider.Right + 8,
            Top = 66,
            Width = 44,
            Height = 20,
            Text = $"{app.VolumePercent}%",
            ForeColor = NormalLabelColor
        };

        var actionButton = new RoundedButton
        {
            Width = actionButtonWidth,
            Height = cardButtonHeight,
            Left = cardWidth - actionButtonWidth - 10,
            Top = cardButtonTop,
            Text = isUnassigned ? "Drag" : "X"
        };
        StyleButton(actionButton);
        if (isUnassigned)
        {
            ClearButtonIcon(actionButton);
        }
        else
        {
            ApplyButtonIcon(actionButton, UiIconKind.Close, iconOnly: true);
        }

        RegisterSliderInteractionEvents(slider);

        muteButton.Click += (_, _) =>
        {
            try
            {
                app.Muted = !app.Muted;
                _lastUserInteractionUtc = DateTime.UtcNow;

                if (activeSession is not null)
                {
                    if (channel is null)
                    {
                        _unassignedAppOverrides[app.ProcessName] = new UnassignedAppOverride(app.VolumePercent, app.Muted);
                        _audioService.ApplyStandaloneVolume(activeSession, app.VolumePercent, app.Muted);
                        activeSession.Muted = app.Muted;
                        activeSession.Volume = Math.Clamp(app.VolumePercent / 100f, 0f, 1f);
                    }
                    else
                    {
                        _audioService.ApplyVolume(activeSession, app.VolumePercent, app.Muted, channel.VolumePercent, channel.Muted);
                    }
                }

                if (channel is null)
                {
                    RefreshUiInPlace();
                    UpdateStatusLabel();
                }
                else
                {
                    SaveAndRebuild();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Mute Error");
            }
        };

        slider.Scroll += (_, _) =>
        {
            sliderLabel.Text = $"{slider.Value}%";
            app.VolumePercent = slider.Value;
            _lastUserInteractionUtc = DateTime.UtcNow;

            try
            {
                if (activeSession is not null)
                {
                    if (channel is null)
                    {
                        _unassignedAppOverrides[app.ProcessName] = new UnassignedAppOverride(app.VolumePercent, app.Muted);
                        activeSession.Volume = Math.Clamp(app.VolumePercent / 100f, 0f, 1f);
                        QueueAppApply(null, app);
                    }
                    else
                    {
                        QueueAppApply(channel, app);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Volume Error");
            }
        };

        slider.MouseUp += (_, _) =>
        {
            _lastUserInteractionUtc = DateTime.UtcNow;
            DispatchPendingAudioApplies();

            if (channel is not null)
            {
                ConfigService.Save(_config, _currentProfilePath);
            }
            else
            {
                RefreshUiInPlace();
                UpdateStatusLabel();
            }
        };

        slider.KeyUp += (_, _) =>
        {
            _lastUserInteractionUtc = DateTime.UtcNow;
            DispatchPendingAudioApplies();

            if (channel is not null)
            {
                ConfigService.Save(_config, _currentProfilePath);
            }
            else
            {
                RefreshUiInPlace();
                UpdateStatusLabel();
            }
        };

        if (isUnassigned)
        {
            var activeSessionForAlias = activeSession;
            if (activeSessionForAlias is not null)
            {
                var aliasMenu = new ContextMenuStrip
                {
                    ShowImageMargin = false,
                    BackColor = HeaderFooterBackColor,
                    ForeColor = NormalLabelColor
                };
                var learnAliasItem = new ToolStripMenuItem("Learn Alias...");
                learnAliasItem.Click += (_, _) => ShowLearnAliasMenu(actionButton, activeSessionForAlias);
                aliasMenu.Items.Add(learnAliasItem);
                actionButton.ContextMenuStrip = aliasMenu;
                panel.ContextMenuStrip = aliasMenu;
                status.ContextMenuStrip = aliasMenu;
                title.ContextMenuStrip = aliasMenu;
                _toolTip.SetToolTip(actionButton, "Drag to assign, or right-click to learn alias");
            }

            actionButton.MouseDown += (_, _) =>
            {
                panel.DoDragDrop(new DragAppData(channel, app), DragDropEffects.Move);
            };
        }
        else
        {
            if (channel is not null)
            {
                var appMenu = new ContextMenuStrip
                {
                    ShowImageMargin = false,
                    BackColor = HeaderFooterBackColor,
                    ForeColor = NormalLabelColor
                };
                var aliasesItem = new ToolStripMenuItem("Aliases...");
                aliasesItem.Click += (_, _) => ShowAliasEditor(channel, app);
                appMenu.Items.Add(aliasesItem);
                panel.ContextMenuStrip = appMenu;
                title.ContextMenuStrip = appMenu;
                status.ContextMenuStrip = appMenu;
                _toolTip.SetToolTip(actionButton, "Remove app, or right-click card to manage aliases");
            }

            actionButton.Click += (_, _) =>
            {
                channel!.Apps.Remove(app);
                SaveAndRebuild();
            };
        }

        panel.Controls.Add(iconBox);
        panel.Controls.Add(title);
        panel.Controls.Add(status);
        panel.Controls.Add(muteButton);
        panel.Controls.Add(meter);
        panel.Controls.Add(slider);
        panel.Controls.Add(sliderLabel);
        panel.Controls.Add(actionButton);

        bool initialIsActive = activeSession is not null;
        bool initialIsMuted = channel is null
            ? (activeSession is not null ? IsUnassignedEffectivelyMuted(activeSession) : app.Muted)
            : (app.Muted || channel.Muted);

        meter.SetTargetLevel(0f);

        var refs = new AppCardRefs
        {
            Panel = panel,
            IconBox = iconBox,
            TitleLabel = title,
            StatusLabel = status,
            MuteButton = muteButton,
            Meter = meter,
            Slider = slider,
            SliderLabel = sliderLabel,
            ActionButton = actionButton,
            ProcessName = app.ProcessName,
            IsUnassigned = isUnassigned
        };

        ApplyAppCardTheme(refs, channel, initialIsActive, initialIsMuted);

        panel.Tag = refs;
        return panel;
    }

    private void RegisterSliderInteractionEvents(DarkSlider slider)
    {
        slider.MouseDown += (_, _) =>
        {
            _isUserAdjustingSlider = true;
        };

        slider.MouseUp += (_, _) =>
        {
            _isUserAdjustingSlider = false;
            _lastUserInteractionUtc = DateTime.UtcNow;
        };

        slider.KeyDown += (_, _) =>
        {
            _isUserAdjustingSlider = true;
        };

        slider.KeyUp += (_, _) =>
        {
            _isUserAdjustingSlider = false;
            _lastUserInteractionUtc = DateTime.UtcNow;
        };

        slider.Enter += (_, _) =>
        {
            _lastUserInteractionUtc = DateTime.UtcNow;
        };

        slider.Leave += (_, _) =>
        {
            _isUserAdjustingSlider = false;
            _lastUserInteractionUtc = DateTime.UtcNow;
        };
    }

    private void StartDragFromControl(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (sender is not Control control)
        {
            return;
        }

        var panel = control as Panel ?? control.Parent;
        if (panel?.AccessibleDescription is not string processName || string.IsNullOrWhiteSpace(processName))
        {
            return;
        }

        AppAssignment? app = null;
        ChannelConfig? sourceChannel = null;

        foreach (var channel in _config.Channels)
        {
            var found = channel.Apps.FirstOrDefault(a =>
                string.Equals(a.ProcessName, processName, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
            {
                app = found;
                sourceChannel = channel;
                break;
            }
        }

        if (app is null && _activeSessions.TryGetValue(processName, out var session))
        {
            app = new AppAssignment
            {
                ProcessName = session.ProcessName,
                DisplayName = session.DisplayName,
                VolumePercent = (int)Math.Round(session.Volume * 100),
                Muted = session.Muted
            };
        }

        if (app is not null)
        {
            panel.DoDragDrop(new DragAppData(sourceChannel, app), DragDropEffects.Move);
        }
    }

    private void ChannelDragDrop(object? sender, DragEventArgs e)
    {
        if (sender is not Control control)
        {
            return;
        }

        ChannelConfig? targetChannel = null;

        if (control.Tag is ChannelConfig directChannel)
        {
            targetChannel = directChannel;
        }
        else if (control.Tag is ChannelCardRefs refs)
        {
            targetChannel = _config.Channels.FirstOrDefault(c =>
                string.Equals(c.Name, refs.ChannelName, StringComparison.OrdinalIgnoreCase));
        }
        else if (control.Parent?.Tag is ChannelCardRefs parentRefs)
        {
            targetChannel = _config.Channels.FirstOrDefault(c =>
                string.Equals(c.Name, parentRefs.ChannelName, StringComparison.OrdinalIgnoreCase));
        }

        if (targetChannel is null)
        {
            return;
        }

        if (e.Data?.GetData(typeof(DragAppData)) is not DragAppData dragData)
        {
            return;
        }

        var existingTarget = targetChannel.Apps.FirstOrDefault(x =>
            string.Equals(x.ProcessName, dragData.App.ProcessName, StringComparison.OrdinalIgnoreCase));

        if (existingTarget is null)
        {
            targetChannel.Apps.Add(new AppAssignment
            {
                ProcessName = dragData.App.ProcessName,
                DisplayName = dragData.App.DisplayName,
                VolumePercent = dragData.App.VolumePercent,
                Muted = dragData.App.Muted
            });
        }

        if (dragData.SourceChannel is not null)
        {
            var existingSource = dragData.SourceChannel.Apps.FirstOrDefault(x =>
                string.Equals(x.ProcessName, dragData.App.ProcessName, StringComparison.OrdinalIgnoreCase));

            if (existingSource is not null && !ReferenceEquals(dragData.SourceChannel, targetChannel))
            {
                dragData.SourceChannel.Apps.Remove(existingSource);
            }
        }

        if (_activeSessions.TryGetValue(dragData.App.ProcessName, out var session))
        {
            var saved = targetChannel.Apps.First(x =>
                string.Equals(x.ProcessName, dragData.App.ProcessName, StringComparison.OrdinalIgnoreCase));

            _audioService.ApplyVolume(
                session,
                saved.VolumePercent,
                saved.Muted,
                targetChannel.VolumePercent,
                targetChannel.Muted);
        }

        SaveAndRebuild();
    }

    private void ApplyChannel(ChannelConfig channel)
    {
        foreach (var app in channel.Apps)
        {
            var session = FindSessionForAssignment(app);
            if (session is not null)
            {
                _audioService.ApplyVolume(
                    session,
                    app.VolumePercent,
                    app.Muted,
                    channel.VolumePercent,
                    IsChannelEffectivelyMuted(channel));
            }
        }
    }

    private static int GetChannelCardHeight(ChannelConfig channel)
    {
        if (channel.IsCollapsed)
        {
            return CollapsedChannelHeight;
        }

        int appSlots = Math.Max(1, channel.Apps.Count);
        return 112 + (appSlots * AppSlotHeight);
    }

    private void EnsureKeyboardHook()
    {
        if (_keyboardHookHandle != IntPtr.Zero)
        {
            return;
        }

        _keyboardHookProc = KeyboardHookCallback;
        _keyboardHookHandle = GlobalKeyboardHook.SetHook(_keyboardHookProc);
    }

    private void SyncKeyboardHookState()
    {
        if (_uiState.GlobalHotkeysEnabled)
        {
            EnsureKeyboardHook();
        }
        else
        {
            ReleaseKeyboardHook();
        }
    }

    private void ReleaseKeyboardHook()
    {
        if (_keyboardHookHandle == IntPtr.Zero)
        {
            return;
        }

        GlobalKeyboardHook.Unhook(_keyboardHookHandle);
        _keyboardHookHandle = IntPtr.Zero;
        _keyboardHookProc = null;
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
        {
            return GlobalKeyboardHook.CallNext(_keyboardHookHandle, nCode, wParam, lParam);
        }

        var msg = (GlobalKeyboardHook.KeyboardMessage)wParam;
        if (msg is not (GlobalKeyboardHook.KeyboardMessage.KeyDown or GlobalKeyboardHook.KeyboardMessage.SysKeyDown or GlobalKeyboardHook.KeyboardMessage.KeyUp or GlobalKeyboardHook.KeyboardMessage.SysKeyUp))
        {
            return GlobalKeyboardHook.CallNext(_keyboardHookHandle, nCode, wParam, lParam);
        }

        var hookStruct = Marshal.PtrToStructure<GlobalKeyboardHook.KbdLlHookStruct>(lParam);
        Keys key = (Keys)hookStruct.vkCode;

        bool handled = msg is GlobalKeyboardHook.KeyboardMessage.KeyDown or GlobalKeyboardHook.KeyboardMessage.SysKeyDown
            ? HandleGlobalKeyDown(key)
            : HandleGlobalKeyUp(key);

        return handled
            ? (IntPtr)1
            : GlobalKeyboardHook.CallNext(_keyboardHookHandle, nCode, wParam, lParam);
    }

    private bool HandleGlobalKeyDown(Keys key)
    {
        if (InvokeRequired)
        {
            return (bool)Invoke(new Func<Keys, bool>(HandleGlobalKeyDown), key);
        }

        if (_suspendHotkeyHandling)
        {
            return false;
        }

        if (HandlePendingHotkeyAssignment(key))
        {
            return true;
        }

        if (HandleSceneHotkeyAction(key))
        {
            return true;
        }

        if (HandleSelectorKeyDown(key))
        {
            return true;
        }

        return HandleChannelHotkeyAction(key);
    }

    private bool HandleGlobalKeyUp(Keys key)
    {
        if (InvokeRequired)
        {
            return (bool)Invoke(new Func<Keys, bool>(HandleGlobalKeyUp), key);
        }

        if (_suspendHotkeyHandling)
        {
            return false;
        }

        return ReleaseSelectorKey(key);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;

        if (HandlePendingHotkeyAssignment(key))
        {
            return true;
        }

        if (HandleSceneHotkeyAction(key))
        {
            return true;
        }

        if (HandleSelectorKeyDown(key))
        {
            return true;
        }

        if (HandleChannelHotkeyAction(key))
        {
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void MainForm_KeyUp(object? sender, KeyEventArgs e)
    {
        if (ReleaseSelectorKey(e.KeyCode))
        {
            e.Handled = true;
        }
    }

    private bool ReleaseSelectorKey(Keys key)
    {
        if (_heldSelectorKeys.Remove(key))
        {
            _heldSelectorOrder.Remove(key);
            if (FindChannelById(_activeHotkeyChannelId)?.Hotkey == key)
            {
                _activeHotkeyChannelId = _heldSelectorOrder
                    .Select(FindChannelByHotkey)
                    .FirstOrDefault(channel => channel is not null)?
                    .Id;
            }

            RefreshUiInPlace();
            UpdateStatusLabel();
            return true;
        }

        return false;
    }

    private bool HandlePendingHotkeyAssignment(Keys key)
    {
        if (_pendingHotkeyChannelId is null)
        {
            return false;
        }

        if (key == Keys.Escape)
        {
            _pendingHotkeyChannelId = null;
            UpdateHotkeyButtons();
            UpdateProfileStatus();
            return true;
        }

        if (!IsAssignableHotkey(key))
        {
            _statusLabel.Text = "Choose a letter, number, or function key.";
            return true;
        }

        var channel = FindChannelById(_pendingHotkeyChannelId);
        _pendingHotkeyChannelId = null;
        if (channel is null)
        {
            UpdateHotkeyButtons();
            return true;
        }

        foreach (var otherChannel in _config.Channels)
        {
            if (!ReferenceEquals(otherChannel, channel) && otherChannel.Hotkey == key)
            {
                string displacedChannelName = otherChannel.Name;
                otherChannel.Hotkey = Keys.None;
                channel.Hotkey = key;
                ConfigService.Save(_config, _currentProfilePath);
                UpdateHotkeyButtons();
                UpdateStatusLabel($"{channel.Name} hotkey: {FormatHotkey(key)} | removed from {displacedChannelName}");
                return true;
            }
        }

        channel.Hotkey = key;
        ConfigService.Save(_config, _currentProfilePath);
        UpdateHotkeyButtons();
        UpdateStatusLabel($"{channel.Name} hotkey: {FormatHotkey(key)}");
        return true;
    }

    private bool HandleSelectorKeyDown(Keys key)
    {
        var channel = FindChannelByHotkey(key);
        if (channel is null || channel.Hotkey == Keys.None)
        {
            return false;
        }

        if (_heldSelectorKeys.Add(key))
        {
            _heldSelectorOrder.Remove(key);
            _heldSelectorOrder.Add(key);
        }

        _activeHotkeyChannelId = channel.Id;
        RefreshUiInPlace();
        UpdateStatusLabel($"Controlling: {channel.Name} | Hold {FormatHotkey(channel.Hotkey)} + {GetChannelHotkeyActionHint()}");
        return true;
    }

    private bool HandleChannelHotkeyAction(Keys key)
    {
        var channel = FindChannelById(_activeHotkeyChannelId);
        if (channel is null)
        {
            return false;
        }

        switch (key)
        {
            case var _ when key == NormalizeActionKey(_uiState.HotkeyVolumeUpKey, Keys.Up):
                ApplyChannelHotkeyChange(channel, Math.Min(100, channel.VolumePercent + NormalizeHotkeyVolumeStep(_uiState.HotkeyVolumeStep)), channel.Muted);
                return true;
            case var _ when key == NormalizeActionKey(_uiState.HotkeyVolumeDownKey, Keys.Down):
                ApplyChannelHotkeyChange(channel, Math.Max(0, channel.VolumePercent - NormalizeHotkeyVolumeStep(_uiState.HotkeyVolumeStep)), channel.Muted);
                return true;
            case var _ when key == NormalizeActionKey(_uiState.HotkeyMuteKey, Keys.M):
                ApplyChannelHotkeyChange(channel, channel.VolumePercent, !channel.Muted);
                return true;
            case var _ when key == NormalizeActionKey(_uiState.HotkeySoloKey, Keys.S):
                ToggleSoloChannel(channel);
                return true;
            default:
                return false;
        }
    }

    private bool HandleSceneHotkeyAction(Keys key)
    {
        if (key == NormalizeActionKey(_uiState.HotkeyPreviousSceneKey, Keys.PageUp))
        {
            return TryApplyAdjacentScene(-1);
        }

        if (key == NormalizeActionKey(_uiState.HotkeyNextSceneKey, Keys.PageDown))
        {
            return TryApplyAdjacentScene(1);
        }

        return false;
    }

    private bool TryApplyAdjacentScene(int direction)
    {
        var scenes = GetOrderedScenes();
        if (scenes.Count == 0)
        {
            UpdateStatusLabel("No saved scenes yet.");
            return true;
        }

        int currentIndex = _lastAppliedSceneName is null
            ? -1
            : scenes.FindIndex(scene => string.Equals(scene.Name, _lastAppliedSceneName, StringComparison.OrdinalIgnoreCase));

        int nextIndex = currentIndex >= 0
            ? (currentIndex + direction + scenes.Count) % scenes.Count
            : direction >= 0 ? 0 : scenes.Count - 1;

        ApplyScene(scenes[nextIndex]);
        return true;
    }

    private List<MixScene> GetOrderedScenes()
    {
        return _config.Scenes
            .OrderBy(scene => scene.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void ToggleSoloChannel(ChannelConfig channel)
    {
        bool wasSoloActive = string.Equals(channel.Id, _soloChannelId, StringComparison.Ordinal);
        bool enteringSolo = _soloChannelId is null && !wasSoloActive;

        if (enteringSolo)
        {
            CaptureSoloUnassignedRestoreStates();
        }

        _soloChannelId = wasSoloActive ? null : channel.Id;
        _lastUserInteractionUtc = DateTime.UtcNow;
        ApplySavedVolumesToActiveSessions();
        if (_soloChannelId is null)
        {
            _soloUnassignedRestoreStates.Clear();
        }
        RefreshUiInPlace();
        UpdateStatusLabel(_soloChannelId is null ? null : $"Solo: {channel.Name}");
    }

    private void CaptureSoloUnassignedRestoreStates()
    {
        _soloUnassignedRestoreStates.Clear();

        var assignedKeys = new HashSet<string>(
            _config.Channels.SelectMany(c => c.Apps).SelectMany(GetAssignmentMatchKeys),
            StringComparer.OrdinalIgnoreCase);

        foreach (var session in _activeSessions.Values)
        {
            if (assignedKeys.Contains(session.ProcessName))
            {
                continue;
            }

            var overrideState = GetUnassignedAppOverride(session);
            _soloUnassignedRestoreStates[session.ProcessName] = overrideState
                ?? new UnassignedAppOverride((int)Math.Round(session.Volume * 100), session.Muted);
        }
    }

    private void ApplyChannelHotkeyChange(ChannelConfig channel, int volumePercent, bool muted)
    {
        channel.VolumePercent = volumePercent;
        channel.Muted = muted;
        _lastUserInteractionUtc = DateTime.UtcNow;
        ApplyChannel(channel);
        ConfigService.Save(_config, _currentProfilePath);
        RefreshUiInPlace();
        UpdateStatusLabel($"Hotkey: {channel.Name} {(channel.Muted ? "muted" : $"{channel.VolumePercent}%")}");
    }

    private static int NormalizeHotkeyVolumeStep(int step)
    {
        return Math.Clamp(step, 1, 20);
    }

    private static Keys NormalizeActionKey(Keys key, Keys fallback)
    {
        return key == Keys.None ? fallback : key;
    }

    private string GetChannelHotkeyActionHint()
    {
        return $"{FormatHotkey(NormalizeActionKey(_uiState.HotkeyVolumeUpKey, Keys.Up))}/{FormatHotkey(NormalizeActionKey(_uiState.HotkeyVolumeDownKey, Keys.Down))}, {FormatHotkey(NormalizeActionKey(_uiState.HotkeyMuteKey, Keys.M))}, {FormatHotkey(NormalizeActionKey(_uiState.HotkeySoloKey, Keys.S))}";
    }

    private string GetSceneHotkeyActionHint()
    {
        return $"{FormatHotkey(NormalizeActionKey(_uiState.HotkeyPreviousSceneKey, Keys.PageUp))}/{FormatHotkey(NormalizeActionKey(_uiState.HotkeyNextSceneKey, Keys.PageDown))}";
    }

    private void UpdateStatusLabel(string? overrideMessage = null)
    {
        if (_statusLabel.IsDisposed)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(overrideMessage))
        {
            SetStatusText(overrideMessage);
            return;
        }

        var soloChannel = FindChannelById(_soloChannelId);
        if (soloChannel is not null)
        {
            SetStatusText($"Solo: {soloChannel.Name}");
            return;
        }

        var activeHotkeyChannel = FindChannelById(_activeHotkeyChannelId);
        if (activeHotkeyChannel is not null)
        {
            SetStatusText($"Controlling: {activeHotkeyChannel.Name} | Hold {FormatHotkey(activeHotkeyChannel.Hotkey)} + {GetChannelHotkeyActionHint()}");
            return;
        }

        string profileName = ConfigService.GetProfileName(_currentProfilePath);
        SetStatusText($"Active apps: {_activeSessions.Count} | Profile: {profileName}");
    }

    private void SetStatusText(string text)
    {
        if (!string.Equals(_statusLabel.Text, text, StringComparison.Ordinal))
        {
            _statusLabel.Text = text;
        }
    }

    private static bool IsAssignableHotkey(Keys key)
    {
        if (key is >= Keys.A and <= Keys.Z)
        {
            return true;
        }

        if (key is >= Keys.D0 and <= Keys.D9)
        {
            return true;
        }

        return key is >= Keys.F1 and <= Keys.F24;
    }
}

public class AppCardRefs
{
    public RoundedPanel Panel { get; set; } = null!;
    public PictureBox IconBox { get; set; } = null!;
    public Label TitleLabel { get; set; } = null!;
    public Label StatusLabel { get; set; } = null!;
    public Button MuteButton { get; set; } = null!;
    public MeterBar Meter { get; set; } = null!;
    public DarkSlider Slider { get; set; } = null!;
    public Label SliderLabel { get; set; } = null!;
    public Button ActionButton { get; set; } = null!;
    public string ProcessName { get; set; } = "";
    public bool IsUnassigned { get; set; }
}

public class ChannelCardRefs
{
    public RoundedPanel OuterPanel { get; set; } = null!;
    public Label DragHandle { get; set; } = null!;
    public TextBox NameBox { get; set; } = null!;
    public Button DeleteButton { get; set; } = null!;
    public Button HotkeyButton { get; set; } = null!;
    public Button CollapseButton { get; set; } = null!;
    public Button UpButton { get; set; } = null!;
    public Button DownButton { get; set; } = null!;
    public Button MuteButton { get; set; } = null!;
    public Button SoloButton { get; set; } = null!;
    public MeterBar Meter { get; set; } = null!;
    public DarkSlider Slider { get; set; } = null!;
    public Label SliderLabel { get; set; } = null!;
    public RoundedFlowLayoutPanel AppsPanel { get; set; } = null!;
    public Label? PlaceholderLabel { get; set; }
    public string ChannelId { get; set; } = "";
    public string ChannelName { get; set; } = "";
    public Dictionary<string, AppCardRefs> AppCards { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class UiState
{
    public int X { get; set; } = -1;
    public int Y { get; set; } = -1;
    public int Width { get; set; } = 1560;
    public int Height { get; set; } = 920;
    public bool IsMaximized { get; set; }
    public int SplitterDistance { get; set; }
    public string ProfilePath { get; set; } = ConfigService.GetDefaultProfilePath();
    public bool GlobalHotkeysEnabled { get; set; } = true;
    public int HotkeyVolumeStep { get; set; } = 2;
    public bool MinimizeToTray { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool StartMinimizedToTray { get; set; }
    public Keys HotkeyVolumeUpKey { get; set; } = Keys.Up;
    public Keys HotkeyVolumeDownKey { get; set; } = Keys.Down;
    public Keys HotkeyMuteKey { get; set; } = Keys.M;
    public Keys HotkeySoloKey { get; set; } = Keys.S;
    public Keys HotkeyPreviousSceneKey { get; set; } = Keys.PageUp;
    public Keys HotkeyNextSceneKey { get; set; } = Keys.PageDown;
}

public record DragAppData(ChannelConfig? SourceChannel, AppAssignment App);
public record DragChannelData(string ChannelName);
public readonly record struct UnassignedAppOverride(int VolumePercent, bool Muted);
public readonly record struct PendingAppApply(string? ChannelId, string ProcessName, bool IsUnassigned);
public readonly record struct QueuedChannelApply(AppSessionInfo Session, int AppVolumePercent, bool AppMuted, int ChannelVolumePercent, bool ChannelMuted);
public readonly record struct QueuedStandaloneApply(AppSessionInfo Session, int VolumePercent, bool Muted);
public readonly record struct HotkeySettingsResult(
    bool GlobalHotkeysEnabled,
    int VolumeStep,
    Keys VolumeUpKey,
    Keys VolumeDownKey,
    Keys MuteKey,
    Keys SoloKey,
    Keys PreviousSceneKey,
    Keys NextSceneKey);

public static class Prompt
{
    public static string ShowDialog(string text, string caption)
        => ShowDialog(text, caption, string.Empty);

    public static string ShowDialog(string text, string caption, string initialValue)
    {
        var prompt = new Form
        {
            Width = 400,
            Height = 226,
            Text = caption,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            BackColor = Color.FromArgb(40, 44, 52),
            ForeColor = Color.FromArgb(235, 238, 242)
        };

        var textLabel = new Label
        {
            Left = 12,
            Top = 18,
            Width = 350,
            Height = 20,
            Text = text,
            ForeColor = Color.FromArgb(235, 238, 242)
        };

        var textBox = new TextBox
        {
            Left = 12,
            Top = 50,
            Width = 350,
            Text = initialValue,
            BackColor = Color.FromArgb(38, 42, 49),
            ForeColor = Color.FromArgb(235, 238, 242),
            BorderStyle = BorderStyle.FixedSingle
        };

        var okButton = new RoundedButton
        {
            Text = "OK",
            Left = 184,
            Top = 126,
            Width = 84,
            Height = 38,
            DialogResult = DialogResult.OK,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(60, 65, 74),
            ForeColor = Color.FromArgb(235, 238, 242)
        };
        okButton.FlatAppearance.BorderColor = Color.FromArgb(92, 98, 110);

        var cancelButton = new RoundedButton
        {
            Text = "Cancel",
            Left = 278,
            Top = 126,
            Width = 96,
            Height = 38,
            DialogResult = DialogResult.Cancel,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(60, 65, 74),
            ForeColor = Color.FromArgb(235, 238, 242)
        };
        cancelButton.FlatAppearance.BorderColor = Color.FromArgb(92, 98, 110);

        prompt.Controls.Add(textLabel);
        prompt.Controls.Add(textBox);
        prompt.Controls.Add(okButton);
        prompt.Controls.Add(cancelButton);

        prompt.AcceptButton = okButton;
        prompt.CancelButton = cancelButton;

        return prompt.ShowDialog() == DialogResult.OK ? textBox.Text : string.Empty;
    }
}

public enum CloseMiniMixerChoice
{
    Cancel,
    MinimizeToTray,
    CloseApp
}

public static class CloseMiniMixerDialog
{
    public static CloseMiniMixerChoice ShowDialog(IWin32Window owner)
    {
        var result = CloseMiniMixerChoice.Cancel;

        using var dialog = new Form
        {
            Width = 430,
            Height = 224,
            ClientSize = new Size(430, 224),
            Text = "Close Mini Mixer",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            BackColor = Color.FromArgb(40, 44, 52),
            ForeColor = Color.FromArgb(235, 238, 242)
        };
        dialog.HandleCreated += (_, _) => DarkModeHelper.TryApplyWindowDarkMode(dialog.Handle);

        var titleLabel = new Label
        {
            Left = 18,
            Top = 18,
            Width = 374,
            Height = 24,
            Text = "What would you like Mini Mixer to do?",
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = dialog.ForeColor,
            BackColor = Color.Transparent
        };

        var bodyLabel = new Label
        {
            Left = 18,
            Top = 52,
            Width = 384,
            Height = 44,
            Text = "You can keep Mini Mixer running in the system tray, close it completely, or cancel and return to the app.",
            ForeColor = Color.FromArgb(200, 206, 214),
            BackColor = Color.Transparent
        };

        var minimizeButton = new RoundedButton
        {
            Text = "Minimize",
            Left = 18,
            Top = 136,
            Width = 118,
            Height = 38
        };
        HotkeySettingsDialog.StyleDialogButton(minimizeButton);
        minimizeButton.Click += (_, _) =>
        {
            result = CloseMiniMixerChoice.MinimizeToTray;
            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
        };

        var closeButton = new RoundedButton
        {
            Text = "Close",
            Left = 144,
            Top = 136,
            Width = 104,
            Height = 38
        };
        HotkeySettingsDialog.StyleDialogButton(closeButton);
        closeButton.BackColor = Color.FromArgb(88, 58, 58);
        closeButton.FlatAppearance.BorderColor = Color.FromArgb(140, 82, 82);
        closeButton.Click += (_, _) =>
        {
            result = CloseMiniMixerChoice.CloseApp;
            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
        };

        var cancelButton = new RoundedButton
        {
            Text = "Cancel",
            Left = 256,
            Top = 136,
            Width = 110,
            Height = 38,
            DialogResult = DialogResult.Cancel
        };
        HotkeySettingsDialog.StyleDialogButton(cancelButton);

        dialog.Controls.Add(titleLabel);
        dialog.Controls.Add(bodyLabel);
        dialog.Controls.Add(minimizeButton);
        dialog.Controls.Add(closeButton);
        dialog.Controls.Add(cancelButton);
        dialog.AcceptButton = minimizeButton;
        dialog.CancelButton = cancelButton;

        if (dialog.ShowDialog(owner) == DialogResult.OK)
        {
            return result;
        }

        return CloseMiniMixerChoice.Cancel;
    }
}

public static class DarkConfirmDialog
{
    public static bool ShowDialog(
        IWin32Window owner,
        string title,
        string message,
        string confirmText = "OK",
        string cancelText = "Cancel",
        bool destructive = false)
    {
        using var dialog = new Form
        {
            Width = 430,
            Height = 210,
            ClientSize = new Size(430, 210),
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            BackColor = Color.FromArgb(40, 44, 52),
            ForeColor = Color.FromArgb(235, 238, 242)
        };
        dialog.HandleCreated += (_, _) => DarkModeHelper.TryApplyWindowDarkMode(dialog.Handle);

        var messageLabel = new Label
        {
            Left = 18,
            Top = 24,
            Width = 384,
            Height = 56,
            Text = message,
            ForeColor = dialog.ForeColor,
            BackColor = Color.Transparent
        };

        var confirmButton = new RoundedButton
        {
            Text = confirmText,
            Left = 186,
            Top = 128,
            Width = 104,
            Height = 38,
            DialogResult = DialogResult.OK
        };
        HotkeySettingsDialog.StyleDialogButton(confirmButton);
        if (destructive)
        {
            confirmButton.BackColor = Color.FromArgb(88, 58, 58);
            confirmButton.FlatAppearance.BorderColor = Color.FromArgb(140, 82, 82);
        }

        var cancelButton = new RoundedButton
        {
            Text = cancelText,
            Left = 300,
            Top = 128,
            Width = 104,
            Height = 38,
            DialogResult = DialogResult.Cancel
        };
        HotkeySettingsDialog.StyleDialogButton(cancelButton);

        dialog.Controls.Add(messageLabel);
        dialog.Controls.Add(confirmButton);
        dialog.Controls.Add(cancelButton);
        dialog.AcceptButton = confirmButton;
        dialog.CancelButton = cancelButton;

        return dialog.ShowDialog(owner) == DialogResult.OK;
    }
}

public static class HotkeySettingsDialog
{
    public static bool ShowDialog(IWin32Window owner, HotkeySettingsResult initialSettings, out HotkeySettingsResult result)
    {
        var currentSettings = initialSettings;

        using var dialog = new Form
        {
            Width = 470,
            Height = 300,
            ClientSize = new Size(470, 300),
            Text = "Hotkey Settings",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            BackColor = Color.FromArgb(40, 44, 52),
            ForeColor = Color.FromArgb(235, 238, 242)
        };
        dialog.HandleCreated += (_, _) => DarkModeHelper.TryApplyWindowDarkMode(dialog.Handle);

        var globalCheck = new CheckBox
        {
            Left = 24,
            Top = 28,
            AutoSize = true,
            Text = "Enable global selector hotkeys",
            Checked = initialSettings.GlobalHotkeysEnabled,
            ForeColor = dialog.ForeColor,
            BackColor = dialog.BackColor
        };

        var stepLabel = new Label
        {
            Left = 24,
            Top = 74,
            AutoSize = true,
            Text = "Volume step per Up/Down press:",
            ForeColor = dialog.ForeColor,
            BackColor = Color.Transparent
        };

        var stepInput = new NumericUpDown
        {
            Left = 24,
            Top = 100,
            Width = 90,
            Minimum = 1,
            Maximum = 20,
            Value = Math.Clamp(initialSettings.VolumeStep, 1, 20),
            BackColor = Color.FromArgb(45, 49, 57),
            ForeColor = dialog.ForeColor,
            BorderStyle = BorderStyle.FixedSingle
        };

        var hintLabel = new Label
        {
            Left = 24,
            Top = 136,
            AutoSize = true,
            MaximumSize = new Size(400, 0),
            Text = $"Hold selector + {FormatActionSummary(currentSettings)}.{Environment.NewLine}Scenes: {FormatSceneSummary(currentSettings)}.",
            ForeColor = Color.FromArgb(180, 188, 202),
            BackColor = Color.Transparent
        };

        var customizeKeysButton = new RoundedButton
        {
            Text = "Customize Keybinds",
            Left = 24,
            Width = 194,
            Height = 32,
            Top = 198
        };
        StyleDialogButton(customizeKeysButton);
        customizeKeysButton.Click += (_, _) =>
        {
            if (HotkeyBindingDialog.ShowDialog(dialog, currentSettings, out var updatedSettings))
            {
                currentSettings = updatedSettings with
                {
                    GlobalHotkeysEnabled = globalCheck.Checked,
                    VolumeStep = (int)stepInput.Value
                };
                hintLabel.Text = $"Hold selector + {FormatActionSummary(currentSettings)}.{Environment.NewLine}Scenes: {FormatSceneSummary(currentSettings)}.";
            }
        };

        var okButton = new RoundedButton
        {
            Text = "OK",
            DialogResult = DialogResult.OK,
            Left = 220,
            Width = 84,
            Height = 32,
            Top = 230,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        StyleDialogButton(okButton);

        var cancelButton = new RoundedButton
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Left = 314,
            Width = 92,
            Height = 32,
            Top = 230,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };
        StyleDialogButton(cancelButton);

        dialog.Controls.Add(globalCheck);
        dialog.Controls.Add(stepLabel);
        dialog.Controls.Add(stepInput);
        dialog.Controls.Add(hintLabel);
        dialog.Controls.Add(customizeKeysButton);
        dialog.Controls.Add(okButton);
        dialog.Controls.Add(cancelButton);
        dialog.AcceptButton = okButton;
        dialog.CancelButton = cancelButton;
        DarkModeHelper.TryApplyDarkTheme(dialog);

        if (dialog.ShowDialog(owner) == DialogResult.OK)
        {
            result = currentSettings with
            {
                GlobalHotkeysEnabled = globalCheck.Checked,
                VolumeStep = (int)stepInput.Value
            };
            return true;
        }

        result = initialSettings;
        return false;
    }

    private static string FormatActionSummary(HotkeySettingsResult settings)
    {
        return $"{MainForm.FormatHotkey(settings.VolumeUpKey)}/{MainForm.FormatHotkey(settings.VolumeDownKey)}, {MainForm.FormatHotkey(settings.MuteKey)}, {MainForm.FormatHotkey(settings.SoloKey)}";
    }

    private static string FormatSceneSummary(HotkeySettingsResult settings)
    {
        return $"{MainForm.FormatHotkey(settings.PreviousSceneKey)}/{MainForm.FormatHotkey(settings.NextSceneKey)}";
    }

    internal static void StyleDialogButton(RoundedButton button)
    {
        button.BackColor = Color.FromArgb(60, 65, 74);
        button.ForeColor = Color.FromArgb(235, 238, 242);
        button.FlatAppearance.BorderColor = Color.FromArgb(120, 130, 146);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(72, 78, 89);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(82, 88, 99);
    }
}

public static class HotkeyBindingDialog
{
    public static bool ShowDialog(IWin32Window owner, HotkeySettingsResult initialSettings, out HotkeySettingsResult result)
    {
        var chosenResult = initialSettings;
        string? pendingBindingName = null;

        using var dialog = new HotkeyCaptureDialogForm
        {
            Width = 548,
            Height = 600,
            ClientSize = new Size(548, 600),
            Text = "Customize Hotkey Actions",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            BackColor = Color.FromArgb(40, 44, 52),
            ForeColor = Color.FromArgb(235, 238, 242),
            KeyPreview = true
        };
        dialog.HandleCreated += (_, _) => DarkModeHelper.TryApplyWindowDarkMode(dialog.Handle);

        var titleLabel = new Label
        {
            Left = 24,
            Top = 20,
            AutoSize = true,
            MaximumSize = new Size(492, 0),
            Text = "Choose the keys used while holding a channel selector.",
            ForeColor = dialog.ForeColor,
            BackColor = Color.Transparent
        };

        var instructionLabel = new Label
        {
            Left = 24,
            Top = 70,
            AutoSize = true,
            MaximumSize = new Size(492, 0),
            Text = "Click a button, then press a key. Right-click to clear it.",
            ForeColor = Color.FromArgb(180, 188, 202),
            BackColor = Color.Transparent
        };

        var volumeUpButton = CreateBindingButton(initialSettings.VolumeUpKey, 128);
        var volumeDownButton = CreateBindingButton(initialSettings.VolumeDownKey, 176);
        var muteButton = CreateBindingButton(initialSettings.MuteKey, 224);
        var soloButton = CreateBindingButton(initialSettings.SoloKey, 272);
        var previousSceneButton = CreateBindingButton(initialSettings.PreviousSceneKey, 320);
        var nextSceneButton = CreateBindingButton(initialSettings.NextSceneKey, 368);

        void RefreshBindingButtons()
        {
            volumeUpButton.Text = pendingBindingName == nameof(chosenResult.VolumeUpKey)
                ? "Press Key"
                : FormatBindingButtonText(chosenResult.VolumeUpKey);
            volumeDownButton.Text = pendingBindingName == nameof(chosenResult.VolumeDownKey)
                ? "Press Key"
                : FormatBindingButtonText(chosenResult.VolumeDownKey);
            muteButton.Text = pendingBindingName == nameof(chosenResult.MuteKey)
                ? "Press Key"
                : FormatBindingButtonText(chosenResult.MuteKey);
            soloButton.Text = pendingBindingName == nameof(chosenResult.SoloKey)
                ? "Press Key"
                : FormatBindingButtonText(chosenResult.SoloKey);
            previousSceneButton.Text = pendingBindingName == nameof(chosenResult.PreviousSceneKey)
                ? "Press Key"
                : FormatBindingButtonText(chosenResult.PreviousSceneKey);
            nextSceneButton.Text = pendingBindingName == nameof(chosenResult.NextSceneKey)
                ? "Press Key"
                : FormatBindingButtonText(chosenResult.NextSceneKey);
        }

        void BeginBinding(string propertyName)
        {
            pendingBindingName = propertyName;
            RefreshBindingButtons();
        }

        void ClearBinding(string propertyName)
        {
            chosenResult = propertyName switch
            {
                nameof(chosenResult.VolumeUpKey) => chosenResult with { VolumeUpKey = Keys.None },
                nameof(chosenResult.VolumeDownKey) => chosenResult with { VolumeDownKey = Keys.None },
                nameof(chosenResult.MuteKey) => chosenResult with { MuteKey = Keys.None },
                nameof(chosenResult.SoloKey) => chosenResult with { SoloKey = Keys.None },
                nameof(chosenResult.PreviousSceneKey) => chosenResult with { PreviousSceneKey = Keys.None },
                nameof(chosenResult.NextSceneKey) => chosenResult with { NextSceneKey = Keys.None },
                _ => chosenResult
            };
            if (pendingBindingName == propertyName)
            {
                pendingBindingName = null;
            }

            RefreshBindingButtons();
        }

        void WireBindingButton(RoundedButton button, string propertyName)
        {
            button.Click += (_, _) => BeginBinding(propertyName);
            button.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                {
                    ClearBinding(propertyName);
                }
            };
        }

        WireBindingButton(volumeUpButton, nameof(chosenResult.VolumeUpKey));
        WireBindingButton(volumeDownButton, nameof(chosenResult.VolumeDownKey));
        WireBindingButton(muteButton, nameof(chosenResult.MuteKey));
        WireBindingButton(soloButton, nameof(chosenResult.SoloKey));
        WireBindingButton(previousSceneButton, nameof(chosenResult.PreviousSceneKey));
        WireBindingButton(nextSceneButton, nameof(chosenResult.NextSceneKey));

        dialog.Controls.Add(titleLabel);
        dialog.Controls.Add(instructionLabel);
        dialog.Controls.Add(CreateBindingLabel("Volume up", 134));
        dialog.Controls.Add(volumeUpButton);
        dialog.Controls.Add(CreateBindingLabel("Volume down", 182));
        dialog.Controls.Add(volumeDownButton);
        dialog.Controls.Add(CreateBindingLabel("Mute toggle", 230));
        dialog.Controls.Add(muteButton);
        dialog.Controls.Add(CreateBindingLabel("Solo toggle", 278));
        dialog.Controls.Add(soloButton);
        dialog.Controls.Add(CreateBindingLabel("Previous scene", 326));
        dialog.Controls.Add(previousSceneButton);
        dialog.Controls.Add(CreateBindingLabel("Next scene", 374));
        dialog.Controls.Add(nextSceneButton);

        var hintLabel = new Label
        {
            Left = 24,
            Top = 438,
            AutoSize = true,
            MaximumSize = new Size(500, 0),
            Text = "Each action key must be unique.",
            ForeColor = Color.FromArgb(180, 188, 202),
            BackColor = Color.Transparent
        };

        var okButton = new RoundedButton
        {
            Text = "OK",
            DialogResult = DialogResult.None,
            Left = 348,
            Top = 540,
            Width = 78,
            Height = 32
        };
        HotkeySettingsDialog.StyleDialogButton(okButton);

        var cancelButton = new RoundedButton
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Left = 436,
            Top = 540,
            Width = 88,
            Height = 32
        };
        HotkeySettingsDialog.StyleDialogButton(cancelButton);
        dialog.OnCapturedKey = key =>
        {
            if (pendingBindingName is null)
            {
                return false;
            }

            if (key == Keys.Escape)
            {
                pendingBindingName = null;
                RefreshBindingButtons();
                return true;
            }

            if (!IsActionBindableKey(key))
            {
                hintLabel.Text = "Use a letter, number, function key, arrow, or navigation key.";
                hintLabel.ForeColor = Color.FromArgb(214, 170, 108);
                return true;
            }

            chosenResult = pendingBindingName switch
            {
                nameof(chosenResult.VolumeUpKey) => chosenResult with { VolumeUpKey = key },
                nameof(chosenResult.VolumeDownKey) => chosenResult with { VolumeDownKey = key },
                nameof(chosenResult.MuteKey) => chosenResult with { MuteKey = key },
                nameof(chosenResult.SoloKey) => chosenResult with { SoloKey = key },
                nameof(chosenResult.PreviousSceneKey) => chosenResult with { PreviousSceneKey = key },
                nameof(chosenResult.NextSceneKey) => chosenResult with { NextSceneKey = key },
                _ => chosenResult
            };

            pendingBindingName = null;
            hintLabel.Text = "Each action key must be unique.";
            hintLabel.ForeColor = Color.FromArgb(180, 188, 202);
            RefreshBindingButtons();
            return true;
        };

        okButton.Click += (_, _) =>
        {
            var selected = new[]
                {
                    chosenResult.VolumeUpKey,
                    chosenResult.VolumeDownKey,
                    chosenResult.MuteKey,
                    chosenResult.SoloKey,
                    chosenResult.PreviousSceneKey,
                    chosenResult.NextSceneKey
                }
                .Where(key => key != Keys.None)
                .ToArray();
            if (selected.Distinct().Count() != selected.Length)
            {
                MessageBox.Show(dialog, "Each action key must be different.", "Customize Hotkey Actions");
                return;
            }

            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
        };

        dialog.Controls.Add(hintLabel);
        dialog.Controls.Add(okButton);
        dialog.Controls.Add(cancelButton);
        dialog.AcceptButton = okButton;
        dialog.CancelButton = cancelButton;
        DarkModeHelper.TryApplyDarkTheme(dialog);
        RefreshBindingButtons();

        if (dialog.ShowDialog(owner) == DialogResult.OK)
        {
            result = chosenResult;
            return true;
        }

        result = initialSettings;
        return false;
    }

    private static Label CreateBindingLabel(string text, int top)
    {
        return new Label
        {
            Left = 24,
            Top = top - 2,
            Width = 140,
            Height = 32,
            Text = text,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(235, 238, 242),
            BackColor = Color.Transparent
        };
    }

    private static RoundedButton CreateBindingButton(Keys initialKey, int top)
    {
        var button = new RoundedButton
        {
            Left = 172,
            Top = top,
            Width = 150,
            Height = 36,
            Text = FormatBindingButtonText(initialKey),
            BackColor = Color.FromArgb(52, 57, 66),
            ForeColor = Color.FromArgb(235, 238, 242)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(92, 98, 110);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(68, 74, 85);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(78, 84, 95);
        return button;
    }

    private static string FormatBindingButtonText(Keys key)
    {
        return key == Keys.None ? "Unbound" : MainForm.FormatHotkey(key);
    }

    private static bool IsActionBindableKey(Keys key)
    {
        if (key is >= Keys.A and <= Keys.Z)
        {
            return true;
        }

        if (key is >= Keys.D0 and <= Keys.D9)
        {
            return true;
        }

        if (key is >= Keys.F1 and <= Keys.F24)
        {
            return true;
        }

        return key is Keys.Up or Keys.Down or Keys.Left or Keys.Right
            or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End
            or Keys.Insert or Keys.Delete or Keys.Space;
    }
}

public class HotkeyCaptureDialogForm : Form
{
    public Func<Keys, bool>? OnCapturedKey { get; set; }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        if (OnCapturedKey?.Invoke(key) == true)
        {
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }
}

public class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkMenuColorTable())
    {
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled
            ? Color.FromArgb(235, 238, 242)
            : Color.FromArgb(150, 156, 166);
        base.OnRenderItemText(e);
    }
}

public class DarkMenuColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Color.FromArgb(40, 44, 52);
    public override Color MenuBorder => Color.FromArgb(82, 88, 98);
    public override Color MenuItemBorder => Color.FromArgb(110, 180, 255);
    public override Color MenuItemSelected => Color.FromArgb(58, 72, 98);
    public override Color MenuItemSelectedGradientBegin => Color.FromArgb(58, 72, 98);
    public override Color MenuItemSelectedGradientEnd => Color.FromArgb(58, 72, 98);
    public override Color MenuItemPressedGradientBegin => Color.FromArgb(48, 53, 61);
    public override Color MenuItemPressedGradientMiddle => Color.FromArgb(48, 53, 61);
    public override Color MenuItemPressedGradientEnd => Color.FromArgb(48, 53, 61);
    public override Color ImageMarginGradientBegin => Color.FromArgb(40, 44, 52);
    public override Color ImageMarginGradientMiddle => Color.FromArgb(40, 44, 52);
    public override Color ImageMarginGradientEnd => Color.FromArgb(40, 44, 52);
    public override Color SeparatorDark => Color.FromArgb(82, 88, 98);
    public override Color SeparatorLight => Color.FromArgb(82, 88, 98);
}

public class DoubleBufferedFlowLayoutPanel : FlowLayoutPanel
{
    public DoubleBufferedFlowLayoutPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }
}

public class RoundedPanel : Panel
{
    private int _cornerRadius = 12;
    private int _borderThickness = 1;
    private Color _borderColor = Color.FromArgb(78, 84, 94);

    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = Math.Max(1, value);
            UpdateRegion();
            Invalidate();
        }
    }

    public int BorderThickness
    {
        get => _borderThickness;
        set
        {
            _borderThickness = Math.Max(1, value);
            Invalidate();
        }
    }

    public Color BorderColor
    {
        get => _borderColor;
        set
        {
            _borderColor = value;
            Invalidate();
        }
    }

    public RoundedPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        DoubleBuffered = true;
        ResizeRedraw = true;
        BorderStyle = BorderStyle.None;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(GetEffectiveBackColor());
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        UpdateRegion();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        var fillRect = Rectangle.Inflate(rect, -1, -1);
        if (fillRect.Width <= 0 || fillRect.Height <= 0)
        {
            fillRect = rect;
        }

        using var path = CreateRoundedPath(fillRect, Math.Min(CornerRadius, Math.Min(fillRect.Width, fillRect.Height) / 2));
        using var fillBrush = new SolidBrush(BackColor);
        using var pen = new Pen(BorderColor, BorderThickness) { Alignment = PenAlignment.Inset };
        e.Graphics.FillPath(fillBrush, path);
        e.Graphics.DrawPath(pen, path);
    }

    private Color GetEffectiveBackColor()
    {
        if (Parent is null)
        {
            return BackColor;
        }

        if (BackColor.A == 0 || BackColor == Color.Transparent)
        {
            return Parent.BackColor;
        }

        return BackColor;
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        using var path = CreateRoundedPath(new Rectangle(0, 0, Width, Height), Math.Min(CornerRadius, Math.Min(Width, Height) / 2));
        Region = new Region(path);
    }

    internal static GraphicsPath CreateRoundedPath(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 1)
        {
            path.AddRectangle(bounds);
            path.CloseFigure();
            return path;
        }

        int diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public class RoundedFlowLayoutPanel : DoubleBufferedFlowLayoutPanel
{
    private int _cornerRadius = 10;
    private int _borderThickness = 1;
    private Color _borderColor = Color.FromArgb(70, 76, 86);

    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = Math.Max(1, value);
            UpdateRegion();
            Invalidate();
        }
    }

    public int BorderThickness
    {
        get => _borderThickness;
        set
        {
            _borderThickness = Math.Max(1, value);
            Invalidate();
        }
    }

    public Color BorderColor
    {
        get => _borderColor;
        set
        {
            _borderColor = value;
            Invalidate();
        }
    }

    public RoundedFlowLayoutPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        DoubleBuffered = true;
        ResizeRedraw = true;
        BorderStyle = BorderStyle.None;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(GetEffectiveBackColor());
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        UpdateRegion();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        var fillRect = Rectangle.Inflate(rect, -1, -1);
        if (fillRect.Width <= 0 || fillRect.Height <= 0)
        {
            fillRect = rect;
        }

        using var path = RoundedPanel.CreateRoundedPath(fillRect, Math.Min(CornerRadius, Math.Min(fillRect.Width, fillRect.Height) / 2));
        using var fillBrush = new SolidBrush(BackColor);
        using var pen = new Pen(BorderColor, BorderThickness) { Alignment = PenAlignment.Inset };
        e.Graphics.FillPath(fillBrush, path);
        e.Graphics.DrawPath(pen, path);
    }

    private Color GetEffectiveBackColor()
    {
        if (Parent is null)
        {
            return BackColor;
        }

        if (BackColor.A == 0 || BackColor == Color.Transparent)
        {
            return Parent.BackColor;
        }

        return BackColor;
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        using var path = RoundedPanel.CreateRoundedPath(new Rectangle(0, 0, Width, Height), Math.Min(CornerRadius, Math.Min(Width, Height) / 2));
        Region = new Region(path);
    }
}

public class RoundedButton : Button
{
    private bool _hovered;
    private bool _pressed;
    private int _cornerRadius = 8;

    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = Math.Max(2, value);
            Invalidate();
        }
    }

    public RoundedButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 1;
        FlatAppearance.MouseDownBackColor = Color.FromArgb(72, 78, 89);
        FlatAppearance.MouseOverBackColor = Color.FromArgb(72, 78, 89);
        UseVisualStyleBackColor = false;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (mevent.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        _pressed = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(GetEffectiveBackColor());

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        Color fillColor = BackColor;
        if (!Enabled)
        {
            fillColor = ControlPaint.Dark(BackColor, 0.12f);
        }
        else if (_pressed)
        {
            fillColor = FlatAppearance.MouseDownBackColor;
        }
        else if (_hovered)
        {
            fillColor = FlatAppearance.MouseOverBackColor;
        }

        Color borderColor = Enabled ? FlatAppearance.BorderColor : ControlPaint.Dark(FlatAppearance.BorderColor, 0.15f);
        Color textColor = Enabled ? ForeColor : ControlPaint.Dark(ForeColor, 0.25f);

        using var path = RoundedPanel.CreateRoundedPath(rect, Math.Min(CornerRadius, Math.Min(rect.Width, rect.Height) / 2));
        using var fillBrush = new SolidBrush(fillColor);
        using var borderPen = new Pen(borderColor);
        e.Graphics.FillPath(fillBrush, path);
        e.Graphics.DrawPath(borderPen, path);

        DrawButtonContent(e.Graphics, rect, textColor);

        if (Focused)
        {
            var focusRect = Rectangle.Inflate(rect, -3, -3);
            using var focusPath = RoundedPanel.CreateRoundedPath(focusRect, Math.Max(2, CornerRadius - 2));
            using var focusPen = new Pen(Color.FromArgb(150, 200, 255)) { DashStyle = DashStyle.Dash };
            e.Graphics.DrawPath(focusPen, focusPath);
        }
    }

    private Color GetEffectiveBackColor()
    {
        Control? current = Parent;
        while (current is not null)
        {
            if (current.BackColor.A == 255)
            {
                return current.BackColor;
            }

            current = current.Parent;
        }

        return SystemColors.Control;
    }

    private void DrawButtonContent(Graphics graphics, Rectangle bounds, Color textColor)
    {
        const int spacing = 6;
        Size imageSize = Image?.Size ?? Size.Empty;
        bool hasImage = Image is not null;
        bool hasText = !string.IsNullOrWhiteSpace(Text);

        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;

        if (hasImage && hasText)
        {
            Size textSize = TextRenderer.MeasureText(graphics, Text, Font, new Size(int.MaxValue, int.MaxValue), flags);
            int totalWidth = imageSize.Width + spacing + textSize.Width;
            int contentLeft = bounds.Left + Math.Max(0, (bounds.Width - totalWidth) / 2);
            int imageTop = bounds.Top + ((bounds.Height - imageSize.Height) / 2);
            graphics.DrawImage(Image!, contentLeft, imageTop, imageSize.Width, imageSize.Height);

            var textRect = new Rectangle(
                contentLeft + imageSize.Width + spacing,
                bounds.Top,
                Math.Max(0, bounds.Right - (contentLeft + imageSize.Width + spacing) - 6),
                bounds.Height);
            TextRenderer.DrawText(graphics, Text, Font, textRect, textColor, flags | TextFormatFlags.Left);
            return;
        }

        if (hasImage)
        {
            int imageLeft = bounds.Left + ((bounds.Width - imageSize.Width) / 2);
            int imageTop = bounds.Top + ((bounds.Height - imageSize.Height) / 2);
            graphics.DrawImage(Image!, imageLeft, imageTop, imageSize.Width, imageSize.Height);
            return;
        }

        if (hasText)
        {
            TextRenderer.DrawText(graphics, Text, Font, bounds, textColor, flags | TextFormatFlags.HorizontalCenter);
        }
    }
}

public static class BrandAssets
{
    public static Icon CreateAppIcon()
    {
        using var bitmap = new Bitmap(64, 64);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        DrawMixerGlyph(graphics, new Rectangle(0, 0, 64, 64));

        IntPtr iconHandle = bitmap.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(iconHandle);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(iconHandle);
        }
    }

    internal static Bitmap CreateUiIcon(MainForm.UiIconKind iconKind, int size, Color color)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        using var pen = new Pen(color, Math.Max(1.6f, size / 8f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var brush = new SolidBrush(color);

        float s = size;
        switch (iconKind)
        {
            case MainForm.UiIconKind.Refresh:
                graphics.DrawArc(pen, s * 0.14f, s * 0.14f, s * 0.62f, s * 0.62f, 35, 250);
                graphics.FillPolygon(brush,
                [
                    new PointF(s * 0.70f, s * 0.12f),
                    new PointF(s * 0.92f, s * 0.18f),
                    new PointF(s * 0.78f, s * 0.34f)
                ]);
                break;
            case MainForm.UiIconKind.Add:
                graphics.DrawLine(pen, s * 0.50f, s * 0.18f, s * 0.50f, s * 0.82f);
                graphics.DrawLine(pen, s * 0.18f, s * 0.50f, s * 0.82f, s * 0.50f);
                break;
            case MainForm.UiIconKind.Profile:
                graphics.DrawEllipse(pen, s * 0.30f, s * 0.16f, s * 0.40f, s * 0.34f);
                graphics.DrawArc(pen, s * 0.18f, s * 0.44f, s * 0.64f, s * 0.36f, 200, 140);
                break;
            case MainForm.UiIconKind.Grip:
                DrawGripDots(graphics, brush, s);
                break;
            case MainForm.UiIconKind.Minus:
                graphics.DrawLine(pen, s * 0.24f, s * 0.50f, s * 0.76f, s * 0.50f);
                break;
            case MainForm.UiIconKind.ChevronRight:
                graphics.DrawLine(pen, s * 0.38f, s * 0.26f, s * 0.62f, s * 0.50f);
                graphics.DrawLine(pen, s * 0.62f, s * 0.50f, s * 0.38f, s * 0.74f);
                break;
            case MainForm.UiIconKind.ChevronUp:
                graphics.DrawLine(pen, s * 0.24f, s * 0.62f, s * 0.50f, s * 0.36f);
                graphics.DrawLine(pen, s * 0.50f, s * 0.36f, s * 0.76f, s * 0.62f);
                break;
            case MainForm.UiIconKind.ChevronDown:
                graphics.DrawLine(pen, s * 0.24f, s * 0.38f, s * 0.50f, s * 0.64f);
                graphics.DrawLine(pen, s * 0.50f, s * 0.64f, s * 0.76f, s * 0.38f);
                break;
            case MainForm.UiIconKind.Trash:
                graphics.DrawRectangle(pen, s * 0.28f, s * 0.32f, s * 0.44f, s * 0.44f);
                graphics.DrawLine(pen, s * 0.24f, s * 0.28f, s * 0.72f, s * 0.28f);
                graphics.DrawLine(pen, s * 0.38f, s * 0.20f, s * 0.62f, s * 0.20f);
                break;
            case MainForm.UiIconKind.Close:
                graphics.DrawLine(pen, s * 0.28f, s * 0.28f, s * 0.72f, s * 0.72f);
                graphics.DrawLine(pen, s * 0.72f, s * 0.28f, s * 0.28f, s * 0.72f);
                break;
            case MainForm.UiIconKind.Drag:
                graphics.DrawLine(pen, s * 0.18f, s * 0.50f, s * 0.68f, s * 0.50f);
                graphics.FillPolygon(brush,
                [
                    new PointF(s * 0.70f, s * 0.32f),
                    new PointF(s * 0.92f, s * 0.50f),
                    new PointF(s * 0.70f, s * 0.68f)
                ]);
                break;
        }

        return bitmap;
    }

    public static void DrawMixerGlyph(Graphics graphics, Rectangle bounds)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var tileRect = Rectangle.Inflate(bounds, -2, -2);
        using var tilePath = CreateRoundedRectangle(tileRect, Math.Max(8, Math.Min(tileRect.Width, tileRect.Height) / 4));
        using var tileBrush = new LinearGradientBrush(tileRect, Color.FromArgb(46, 52, 60), Color.FromArgb(34, 38, 44), LinearGradientMode.Vertical);
        using var tilePen = new Pen(Color.FromArgb(92, 98, 110));
        graphics.FillPath(tileBrush, tilePath);
        graphics.DrawPath(tilePen, tilePath);

        float railWidth = tileRect.Width / 9f;
        float knobRadius = tileRect.Width / 7.5f;
        float top = tileRect.Top + (tileRect.Height * 0.18f);
        float bottom = tileRect.Bottom - (tileRect.Height * 0.18f);
        float[] centers =
        {
            tileRect.Left + (tileRect.Width * 0.28f),
            tileRect.Left + (tileRect.Width * 0.50f),
            tileRect.Left + (tileRect.Width * 0.72f)
        };
        float[] knobCenters =
        {
            tileRect.Top + (tileRect.Height * 0.42f),
            tileRect.Top + (tileRect.Height * 0.62f),
            tileRect.Top + (tileRect.Height * 0.33f)
        };

        using var railBrush = new SolidBrush(Color.FromArgb(83, 90, 102));
        using var accentBrush = new SolidBrush(Color.FromArgb(110, 180, 255));
        using var knobBrush = new SolidBrush(Color.FromArgb(235, 238, 242));
        using var knobAccentBrush = new SolidBrush(Color.FromArgb(162, 210, 255));
        using var knobPen = new Pen(Color.FromArgb(24, 28, 34));

        for (int i = 0; i < centers.Length; i++)
        {
            var railRect = RectangleF.FromLTRB(centers[i] - (railWidth / 2f), top, centers[i] + (railWidth / 2f), bottom);
            FillRoundedRectangle(graphics, i == 1 ? accentBrush : railBrush, railRect, railWidth / 2f);

            float knobSize = knobRadius * 2f;
            var knobRect = new RectangleF(
                centers[i] - knobRadius,
                knobCenters[i] - knobRadius,
                knobSize,
                knobSize);

            graphics.FillEllipse(i == 1 ? knobAccentBrush : knobBrush, knobRect);
            graphics.DrawEllipse(knobPen, knobRect);
        }
    }

    private static GraphicsPath CreateRoundedRectangle(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 1)
        {
            path.AddRectangle(rect);
            path.CloseFigure();
            return path;
        }

        int diameter = radius * 2;
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void FillRoundedRectangle(Graphics graphics, Brush brush, RectangleF rect, float radius)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        using var path = new GraphicsPath();
        float diameter = radius * 2f;
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        graphics.FillPath(brush, path);
    }

    private static void DrawGripDots(Graphics graphics, Brush brush, float size)
    {
        float dot = Math.Max(1.8f, size / 8f);
        float[] xs = [size * 0.34f, size * 0.66f];
        float[] ys = [size * 0.26f, size * 0.50f, size * 0.74f];

        foreach (float x in xs)
        {
            foreach (float y in ys)
            {
                graphics.FillEllipse(brush, x - (dot / 2f), y - (dot / 2f), dot, dot);
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);
}

public class BrandMark : Control
{
    public BrandMark()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        BrandAssets.DrawMixerGlyph(e.Graphics, ClientRectangle);
    }
}

internal static class GlobalKeyboardHook
{
    private const int WhKeyboardLl = 13;

    internal enum KeyboardMessage : int
    {
        KeyDown = 0x0100,
        KeyUp = 0x0101,
        SysKeyDown = 0x0104,
        SysKeyUp = 0x0105
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KbdLlHookStruct
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    internal delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    internal static IntPtr SetHook(HookProc callback)
    {
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule;
        IntPtr moduleHandle = GetModuleHandle(module?.ModuleName);
        return SetWindowsHookEx(WhKeyboardLl, callback, moduleHandle, 0);
    }

    internal static void Unhook(IntPtr handle)
    {
        if (handle != IntPtr.Zero)
        {
            _ = UnhookWindowsHookEx(handle);
        }
    }

    internal static IntPtr CallNext(IntPtr handle, int nCode, IntPtr wParam, IntPtr lParam)
        => CallNextHookEx(handle, nCode, wParam, lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);
}

public class DarkSlider : Control
{
    private int _minimum;
    private int _maximum = 100;
    private int _value;
    private bool _dragging;

    public event EventHandler? Scroll;

    public Color TrackColor { get; set; } = Color.FromArgb(53, 58, 66);
    public Color FillColor { get; set; } = Color.FromArgb(110, 180, 255);
    public Color ThumbColor { get; set; } = Color.FromArgb(235, 238, 242);
    public Color DisabledTrackColor { get; set; } = Color.FromArgb(66, 70, 78);
    public Color DisabledThumbColor { get; set; } = Color.FromArgb(140, 146, 156);

    public int Minimum
    {
        get => _minimum;
        set
        {
            _minimum = value;
            if (_maximum < _minimum)
            {
                _maximum = _minimum;
            }

            Value = Math.Clamp(_value, _minimum, _maximum);
            Invalidate();
        }
    }

    public int Maximum
    {
        get => _maximum;
        set
        {
            _maximum = Math.Max(value, _minimum);
            Value = Math.Clamp(_value, _minimum, _maximum);
            Invalidate();
        }
    }

    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, _minimum, _maximum);
            if (_value == clamped)
            {
                return;
            }

            _value = clamped;
            Invalidate();
            Scroll?.Invoke(this, EventArgs.Empty);
        }
    }

    public DarkSlider()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);

        TabStop = true;
        Height = 26;
        Width = 160;
        Margin = new Padding(0);
        BackColor = Color.FromArgb(48, 53, 61);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        return key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageDown or Keys.PageUp
            || base.IsInputKey(keyData);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        Focus();
        Capture = true;
        _dragging = true;
        UpdateValueFromMouse(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_dragging && Enabled)
        {
            UpdateValueFromMouse(e.X);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Capture = false;
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        int nextValue = _value;
        switch (e.KeyCode)
        {
            case Keys.Left:
            case Keys.Down:
                nextValue--;
                break;
            case Keys.Right:
            case Keys.Up:
                nextValue++;
                break;
            case Keys.PageDown:
                nextValue -= 10;
                break;
            case Keys.PageUp:
                nextValue += 10;
                break;
            case Keys.Home:
                nextValue = _minimum;
                break;
            case Keys.End:
                nextValue = _maximum;
                break;
            default:
                return;
        }

        Value = nextValue;
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        Rectangle rect = ClientRectangle;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        int thumbDiameter = Math.Min(16, Math.Max(12, rect.Height - 6));
        int trackHeight = 6;
        int trackLeft = thumbDiameter / 2;
        int trackWidth = Math.Max(1, rect.Width - thumbDiameter);
        int trackTop = (rect.Height - trackHeight) / 2;

        var trackRect = new Rectangle(trackLeft, trackTop, trackWidth, trackHeight);

        float range = Math.Max(1, _maximum - _minimum);
        float normalized = (_value - _minimum) / range;
        int fillWidth = (int)Math.Round(trackRect.Width * normalized);
        var fillRect = new Rectangle(trackRect.X, trackRect.Y, Math.Max(0, fillWidth), trackRect.Height);

        using var trackBrush = new SolidBrush(Enabled ? TrackColor : DisabledTrackColor);
        using var fillBrush = new SolidBrush(Enabled ? FillColor : DisabledTrackColor);
        using var thumbBrush = new SolidBrush(Enabled ? ThumbColor : DisabledThumbColor);
        using var borderPen = new Pen(Color.FromArgb(28, 31, 36));
        using var focusPen = new Pen(Color.FromArgb(150, 200, 255)) { DashStyle = DashStyle.Dash };

        FillRoundedRectangle(e.Graphics, trackBrush, trackRect, trackRect.Height / 2f);
        if (fillRect.Width > 0)
        {
            FillRoundedRectangle(e.Graphics, fillBrush, fillRect, fillRect.Height / 2f);
        }

        int thumbX = trackRect.X + (int)Math.Round(trackRect.Width * normalized) - (thumbDiameter / 2);
        int thumbY = (rect.Height - thumbDiameter) / 2;
        var thumbRect = new Rectangle(
            Math.Clamp(thumbX, 0, Math.Max(0, rect.Width - thumbDiameter)),
            thumbY,
            thumbDiameter,
            thumbDiameter);

        e.Graphics.FillEllipse(thumbBrush, thumbRect);
        e.Graphics.DrawEllipse(borderPen, thumbRect);

        if (Focused)
        {
            var focusRect = Rectangle.Inflate(rect, -1, -1);
            e.Graphics.DrawRectangle(focusPen, focusRect);
        }
    }

    private void UpdateValueFromMouse(int mouseX)
    {
        int thumbDiameter = Math.Min(16, Math.Max(12, Height - 6));
        int trackLeft = thumbDiameter / 2;
        int trackWidth = Math.Max(1, Width - thumbDiameter);
        float ratio = Math.Clamp((mouseX - trackLeft) / (float)trackWidth, 0f, 1f);
        Value = _minimum + (int)Math.Round((_maximum - _minimum) * ratio);
    }

    private static void FillRoundedRectangle(Graphics graphics, Brush brush, Rectangle rect, float radius)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        using var path = new GraphicsPath();
        float diameter = radius * 2;

        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();

        graphics.FillPath(brush, path);
    }
}

public class MeterBar : Control
{
    private float _displayLevel;
    private float _targetLevel;

    public bool IsMuted { get; set; }

    public MeterBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        Height = 6;
        Width = 100;
        Margin = new Padding(0);
    }

    public void SetTargetLevel(float value)
    {
        _targetLevel = Math.Clamp(value, 0f, 1f);
    }

    public void AnimateStep()
    {
        float previous = _displayLevel;

        if (_targetLevel > _displayLevel)
        {
            _displayLevel = Math.Min(_targetLevel, _displayLevel + 0.18f);
        }
        else
        {
            _displayLevel = Math.Max(_targetLevel, _displayLevel - 0.035f);
        }

        if (Math.Abs(_displayLevel - previous) >= 0.0025f)
        {
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.SmoothingMode = SmoothingMode.None;
        var rect = ClientRectangle;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        using var backgroundBrush = new SolidBrush(Color.FromArgb(70, 76, 86));
        e.Graphics.FillRectangle(backgroundBrush, rect);

        int fillWidth = (int)Math.Round(rect.Width * _displayLevel);
        if (fillWidth > 0)
        {
            var fillRect = new Rectangle(rect.X, rect.Y, fillWidth, rect.Height);

            if (IsMuted)
            {
                using var mutedBrush = new SolidBrush(Color.FromArgb(205, 150, 150));
                e.Graphics.FillRectangle(mutedBrush, fillRect);
            }
            else
            {
                using var brush = new LinearGradientBrush(fillRect, Color.LimeGreen, Color.Red, LinearGradientMode.Horizontal);
                e.Graphics.FillRectangle(brush, fillRect);
            }
        }

        using var borderPen = new Pen(Color.FromArgb(110, 116, 126));
        e.Graphics.DrawRectangle(borderPen, 0, 0, rect.Width - 1, rect.Height - 1);
    }
}
