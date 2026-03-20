using System.Collections.Generic;
using System.Windows.Forms;

namespace MiniMixerApp;

public class MixerConfig
{
    public List<ChannelConfig> Channels { get; set; } = new();
    public List<MixScene> Scenes { get; set; } = new();
}

public class ChannelConfig
{
    public string Id { get; set; } = System.Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New Channel";
    public int VolumePercent { get; set; } = 100;
    public bool Muted { get; set; }
    public bool IsCollapsed { get; set; }
    public Keys Hotkey { get; set; } = Keys.None;
    public List<AppAssignment> Apps { get; set; } = new();
}

public class AppAssignment
{
    public string ProcessName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public List<string> MatchAliases { get; set; } = new();
    public int VolumePercent { get; set; } = 100;
    public bool Muted { get; set; }
}

public class AppSessionInfo
{
    public string ProcessName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string ExecutablePath { get; set; } = "";
    public int ProcessId { get; set; }
    public float Volume { get; set; }
    public bool Muted { get; set; }
    public float PeakLevel { get; set; }
    public ISimpleAudioVolume? SimpleAudioVolume { get; set; }
}

public class MixScene
{
    public string Name { get; set; } = "New Scene";
    public List<ChannelSceneState> Channels { get; set; } = new();
}

public class ChannelSceneState
{
    public string ChannelId { get; set; } = string.Empty;
    public int VolumePercent { get; set; } = 100;
    public bool Muted { get; set; }
    public List<AppSceneState> Apps { get; set; } = new();
}

public class AppSceneState
{
    public string ProcessName { get; set; } = string.Empty;
    public int VolumePercent { get; set; } = 100;
    public bool Muted { get; set; }
}
