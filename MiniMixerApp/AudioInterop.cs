using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.IO;

namespace MiniMixerApp;

public class AudioSessionService
{
    public List<AppSessionInfo> GetActiveSessions()
    {
        var sessions = new List<AppSessionInfo>();
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? deviceCollection = null;

        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(EDataFlow.eRender, DeviceState.ACTIVE, out deviceCollection));
            Marshal.ThrowExceptionForHR(deviceCollection.GetCount(out var deviceCount));

            for (var deviceIndex = 0; deviceIndex < deviceCount; deviceIndex++)
            {
                IMMDevice? device = null;
                object? managerObj = null;
                IAudioSessionManager2? manager = null;
                IAudioSessionEnumerator? sessionEnumerator = null;

                try
                {
                    Marshal.ThrowExceptionForHR(deviceCollection.Item(deviceIndex, out device));

                    var iid = typeof(IAudioSessionManager2).GUID;
                    Marshal.ThrowExceptionForHR(device.Activate(ref iid, CLSCTX.ALL, IntPtr.Zero, out managerObj));
                    manager = (IAudioSessionManager2)managerObj;

                    Marshal.ThrowExceptionForHR(manager.GetSessionEnumerator(out sessionEnumerator));
                    Marshal.ThrowExceptionForHR(sessionEnumerator.GetCount(out var count));

                    for (var i = 0; i < count; i++)
                    {
                        Marshal.ThrowExceptionForHR(sessionEnumerator.GetSession(i, out var sessionControl));
                        if (sessionControl is null)
                        {
                            continue;
                        }

                        try
                        {
                            var sessionControl2 = (IAudioSessionControl2)sessionControl;
                            sessionControl2.GetProcessId(out var pid);

                            if (pid == 0)
                            {
                                continue;
                            }

                            string processName;
                            string executablePath = string.Empty;
                            try
                            {
                                using var process = Process.GetProcessById((int)pid);
                                processName = process.ProcessName + ".exe";
                                try
                                {
                                    executablePath = process.MainModule?.FileName ?? string.Empty;
                                }
                                catch
                                {
                                    executablePath = string.Empty;
                                }
                            }
                            catch
                            {
                                processName = $"pid-{pid}";
                            }

                            if (string.Equals(processName, "SystemSoundsService.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            var simpleVolume = (ISimpleAudioVolume)sessionControl;
                            simpleVolume.GetMasterVolume(out var volume);
                            simpleVolume.GetMute(out var mute);

                            float peakLevel = 0f;
                            try
                            {
                                var meter = (IAudioMeterInformation)sessionControl;
                                meter.GetPeakValue(out peakLevel);
                            }
                            catch
                            {
                                peakLevel = 0f;
                            }

                            sessionControl.GetDisplayName(out var displayName);
                            displayName = ResolveFriendlyDisplayName(processName, displayName, executablePath);

                            var existing = sessions.FirstOrDefault(x =>
                                string.Equals(x.ProcessName, processName, StringComparison.OrdinalIgnoreCase));

                            if (existing is null)
                            {
                                sessions.Add(new AppSessionInfo
                                {
                                    ProcessName = processName,
                                    DisplayName = displayName,
                                    ExecutablePath = executablePath,
                                    ProcessId = (int)pid,
                                    Volume = volume,
                                    Muted = mute,
                                    PeakLevel = peakLevel,
                                    SimpleAudioVolume = simpleVolume
                                });
                            }
                            else
                            {
                                existing.SimpleAudioVolume = simpleVolume;
                                existing.ProcessId = (int)pid;
                                existing.Volume = volume;
                                existing.Muted = mute;
                                existing.PeakLevel = Math.Max(existing.PeakLevel, peakLevel);
                                if (string.IsNullOrWhiteSpace(existing.ExecutablePath) && !string.IsNullOrWhiteSpace(executablePath))
                                {
                                    existing.ExecutablePath = executablePath;
                                }

                                if (!string.IsNullOrWhiteSpace(displayName))
                                {
                                    existing.DisplayName = displayName;
                                }
                            }
                        }
                        catch
                        {
                            // Skip individual session failures so one bad session
                            // on a device does not prevent the rest of the devices from loading.
                        }
                        finally
                        {
                            // Intentionally not releasing sessionControl here because
                            // the session's audio interfaces are still being used after enumeration.
                        }
                    }
                }
                finally
                {
                    if (sessionEnumerator is not null) Marshal.ReleaseComObject(sessionEnumerator);
                    if (manager is not null) Marshal.ReleaseComObject(manager);
                    if (managerObj is not null && Marshal.IsComObject(managerObj)) Marshal.ReleaseComObject(managerObj);
                    if (device is not null) Marshal.ReleaseComObject(device);
                }
            }
        }
        finally
        {
            if (deviceCollection is not null) Marshal.ReleaseComObject(deviceCollection);
            if (enumerator is not null) Marshal.ReleaseComObject(enumerator);
        }

        return sessions.OrderBy(x => x.DisplayName).ToList();
    }

    private static string ResolveFriendlyDisplayName(string processName, string? sessionDisplayName, string executablePath)
    {
        string processBaseName = Path.GetFileNameWithoutExtension(processName);

        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            try
            {
                var fileInfo = FileVersionInfo.GetVersionInfo(executablePath);
                if (!string.IsNullOrWhiteSpace(fileInfo.FileDescription))
                {
                    return fileInfo.FileDescription.Trim();
                }
            }
            catch
            {
            }
        }

        if (!string.IsNullOrWhiteSpace(sessionDisplayName))
        {
            string trimmed = sessionDisplayName.Trim();
            if (!LooksLikeSystemPath(trimmed) && !string.Equals(trimmed, processBaseName, StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }
        }

        if (!string.IsNullOrWhiteSpace(processBaseName))
        {
            return processBaseName;
        }

        return processName;
    }

    private static bool LooksLikeSystemPath(string value)
    {
        return value.Contains(@":\") ||
               value.Contains(@"\System32\", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("%SystemRoot%", StringComparison.OrdinalIgnoreCase) ||
               value.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
               value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    public void ApplyVolume(AppSessionInfo session, int appVolumePercent, bool appMuted, int channelVolumePercent, bool channelMuted)
    {
        if (session.SimpleAudioVolume is null)
        {
            return;
        }

        var effective = Math.Clamp((appVolumePercent / 100f) * (channelVolumePercent / 100f), 0f, 1f);
        session.SimpleAudioVolume.SetMasterVolume(effective, Guid.Empty);
        session.SimpleAudioVolume.SetMute(appMuted || channelMuted, Guid.Empty);
    }

    public void ApplyStandaloneVolume(AppSessionInfo session, int appVolumePercent, bool appMuted)
    {
        if (session.SimpleAudioVolume is null)
        {
            return;
        }

        var effective = Math.Clamp(appVolumePercent / 100f, 0f, 1f);
        session.SimpleAudioVolume.SetMasterVolume(effective, Guid.Empty);
        session.SimpleAudioVolume.SetMute(appMuted, Guid.Empty);
    }
}

[ComImport]
[Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorComObject
{
}

[Flags]
public enum CLSCTX : uint
{
    INPROC_SERVER = 0x1,
    INPROC_HANDLER = 0x2,
    LOCAL_SERVER = 0x4,
    INPROC_SERVER16 = 0x8,
    REMOTE_SERVER = 0x10,
    INPROC_HANDLER16 = 0x20,
    RESERVED1 = 0x40,
    RESERVED2 = 0x80,
    RESERVED3 = 0x100,
    RESERVED4 = 0x200,
    NO_CODE_DOWNLOAD = 0x400,
    RESERVED5 = 0x800,
    NO_CUSTOM_MARSHAL = 0x1000,
    ENABLE_CODE_DOWNLOAD = 0x2000,
    NO_FAILURE_LOG = 0x4000,
    DISABLE_AAA = 0x8000,
    ENABLE_AAA = 0x10000,
    FROM_DEFAULT_CONTEXT = 0x20000,
    ACTIVATE_X86_SERVER = 0x40000,
    ACTIVATE_32_BIT_SERVER = ACTIVATE_X86_SERVER,
    ACTIVATE_64_BIT_SERVER = 0x80000,
    ENABLE_CLOAKING = 0x100000,
    APPCONTAINER = 0x400000,
    ACTIVATE_AAA_AS_IU = 0x800000,
    PS_DLL = 0x80000000,
    ALL = INPROC_SERVER | INPROC_HANDLER | LOCAL_SERVER | REMOTE_SERVER
}

public enum EDataFlow
{
    eRender,
    eCapture,
    eAll,
    EDataFlow_enum_count
}

public enum ERole
{
    eConsole,
    eMultimedia,
    eCommunications,
    ERole_enum_count
}

[ComImport]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMMDeviceEnumerator
{
    [PreserveSig]
    int EnumAudioEndpoints(EDataFlow dataFlow, DeviceState dwStateMask, out IMMDeviceCollection ppDevices);

    [PreserveSig]
    int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppDevice);

    [PreserveSig]
    int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);

    [PreserveSig]
    int RegisterEndpointNotificationCallback(IntPtr pClient);

    [PreserveSig]
    int UnregisterEndpointNotificationCallback(IntPtr pClient);
}

[ComImport]
[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMMDevice
{
    [PreserveSig]
    int Activate(ref Guid iid, CLSCTX dwClsCtx, IntPtr pActivationParams,
        [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

    [PreserveSig]
    int OpenPropertyStore(StorageAccessMode stgmAccess, out IPropertyStore ppProperties);

    [PreserveSig]
    int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
}

[ComImport]
[Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMMDeviceCollection
{
    [PreserveSig]
    int GetCount(out int pcDevices);

    [PreserveSig]
    int Item(int nDevice, out IMMDevice ppDevice);
}

[ComImport]
[Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPropertyStore
{
    [PreserveSig]
    int GetCount(out int cProps);

    [PreserveSig]
    int GetAt(int iProp, out PROPERTYKEY pkey);

    [PreserveSig]
    int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
}

[ComImport]
[Guid("BFA971F1-4D5E-40BB-935E-967039BFBEE4")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioSessionManager2
{
    int NotImpl0();
    int NotImpl1();

    [PreserveSig]
    int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
}

[ComImport]
[Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioSessionEnumerator
{
    [PreserveSig]
    int GetCount(out int SessionCount);

    [PreserveSig]
    int GetSession(int SessionCount, out IAudioSessionControl Session);
}

[ComImport]
[Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioSessionControl
{
    [PreserveSig] int GetState(out int pRetVal);
    [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
    [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, Guid EventContext);
    [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
    [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, Guid EventContext);
    [PreserveSig] int GetGroupingParam(out Guid pRetVal);
    [PreserveSig] int SetGroupingParam(Guid Override, Guid EventContext);
    [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
    [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
}

[ComImport]
[Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioSessionControl2
{
    [PreserveSig] int GetState(out int pRetVal);
    [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
    [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, Guid EventContext);
    [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
    [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, Guid EventContext);
    [PreserveSig] int GetGroupingParam(out Guid pRetVal);
    [PreserveSig] int SetGroupingParam(Guid Override, Guid EventContext);
    [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
    [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
    [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
    [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
    [PreserveSig] int GetProcessId(out uint pRetVal);
    [PreserveSig] int IsSystemSoundsSession();
    [PreserveSig] int SetDuckingPreference(bool optOut);
}

[ComImport]
[Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISimpleAudioVolume
{
    [PreserveSig] int SetMasterVolume(float fLevel, Guid EventContext);
    [PreserveSig] int GetMasterVolume(out float pfLevel);
    [PreserveSig] int SetMute(bool bMute, Guid EventContext);
    [PreserveSig] int GetMute(out bool pbMute);
}

[ComImport]
[Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAudioMeterInformation
{
    [PreserveSig] int GetPeakValue(out float pfPeak);
    [PreserveSig] int GetMeteringChannelCount(out int pnChannelCount);
    [PreserveSig] int GetChannelsPeakValues(int u32ChannelCount, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] afPeakValues);
    [PreserveSig] int QueryHardwareSupport(out int pdwHardwareSupportMask);
}

[Flags]
public enum DeviceState : uint
{
    ACTIVE = 0x00000001,
    DISABLED = 0x00000002,
    NOTPRESENT = 0x00000004,
    UNPLUGGED = 0x00000008,
    MASK_ALL = 0x0000000F
}

public enum StorageAccessMode : uint
{
    Read = 0x00000000
}

[StructLayout(LayoutKind.Sequential)]
public struct PROPERTYKEY
{
    public Guid fmtid;
    public uint pid;

    public PROPERTYKEY(Guid formatId, uint propertyId)
    {
        fmtid = formatId;
        pid = propertyId;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct PROPVARIANT : IDisposable
{
    private ushort vt;
    private ushort wReserved1;
    private ushort wReserved2;
    private ushort wReserved3;
    private IntPtr p;
    private int p2;

    public string GetValue()
    {
        return vt switch
        {
            31 => Marshal.PtrToStringUni(p) ?? string.Empty,
            _ => string.Empty
        };
    }

    public void Dispose()
    {
        PropVariantClear(ref this);
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT pvar);
}
