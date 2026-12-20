using System.Runtime.InteropServices;
using SoundSwitcher.Interop;

namespace SoundSwitcher;

internal sealed record AudioDevice(string Id, string Name);

/// <summary>
/// Enumerates audio output devices, reads/sets the Windows default output, and
/// raises <see cref="DevicesChanged"/> (on the UI thread) when anything changes.
/// </summary>
internal sealed class AudioDeviceManager : IDisposable
{
    private readonly IMMDeviceEnumerator _enumerator;
    private readonly NotificationClient _notificationClient;
    private bool _disposed;

    public event Action? DevicesChanged;

    public AudioDeviceManager()
    {
        _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();

        var context = SynchronizationContext.Current
            ?? throw new InvalidOperationException("AudioDeviceManager must be created on the UI thread.");
        _notificationClient = new NotificationClient(() =>
            context.Post(_ => { if (!_disposed) DevicesChanged?.Invoke(); }, null));
        _enumerator.RegisterEndpointNotificationCallback(_notificationClient);
    }

    /// <summary>All currently active (plugged in and enabled) output devices, sorted by name.</summary>
    public IReadOnlyList<AudioDevice> GetOutputDevices()
    {
        var result = new List<AudioDevice>();
        _enumerator.EnumAudioEndpoints(EDataFlow.Render, DeviceStates.Active, out var collection);
        try
        {
            collection.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                collection.Item(i, out var device);
                try
                {
                    device.GetId(out var id);
                    result.Add(new AudioDevice(id, GetFriendlyName(device) ?? id));
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(collection);
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    /// <summary>The id of the current default output device, or null if there is none.</summary>
    public string? GetDefaultOutputId()
    {
        try
        {
            _enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out var device);
            try
            {
                device.GetId(out var id);
                return id;
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch (COMException)
        {
            return null; // E_NOTFOUND: no output devices at all
        }
    }

    /// <summary>Makes the device the default for all roles (console, multimedia, communications).</summary>
    public void SetDefaultOutput(string deviceId)
    {
        var policyConfig = (IPolicyConfig)new PolicyConfigClientComObject();
        try
        {
            foreach (var role in new[] { ERole.Console, ERole.Multimedia, ERole.Communications })
            {
                Marshal.ThrowExceptionForHR(policyConfig.SetDefaultEndpoint(deviceId, role));
            }
        }
        finally
        {
            Marshal.ReleaseComObject(policyConfig);
        }
    }

    private static string? GetFriendlyName(IMMDevice device)
    {
        const int STGM_READ = 0;
        device.OpenPropertyStore(STGM_READ, out var store);
        try
        {
            var key = PropertyKey.DeviceFriendlyName;
            store.GetValue(ref key, out var value);
            try
            {
                return value.VarType == PropVariant.VT_LPWSTR ? Marshal.PtrToStringUni(value.Value) : null;
            }
            finally
            {
                Ole32.PropVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _enumerator.UnregisterEndpointNotificationCallback(_notificationClient);
        }
        catch (COMException)
        {
            // Shutting down anyway.
        }
        Marshal.ReleaseComObject(_enumerator);
    }

    /// <summary>
    /// Receives callbacks on a COM worker thread. Calling back into the enumerator from here
    /// is not allowed, so it only signals; the handler is posted to the UI thread.
    /// </summary>
    private sealed class NotificationClient(Action onChange) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, uint newState) => onChange();
        public void OnDeviceAdded(string deviceId) => onChange();
        public void OnDeviceRemoved(string deviceId) => onChange();

        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? defaultDeviceId)
        {
            // Fires once per role; react to one of them only.
            if (flow == EDataFlow.Render && role == ERole.Multimedia) onChange();
        }

        public void OnPropertyValueChanged(string deviceId, PropertyKey key)
        {
            if (key.FormatId == PropertyKey.DeviceFriendlyName.FormatId &&
                key.PropertyId == PropertyKey.DeviceFriendlyName.PropertyId)
            {
                onChange(); // device was renamed
            }
        }
    }
}
