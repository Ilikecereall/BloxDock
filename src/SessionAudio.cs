using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BloxDock
{
    // Enumerate playback endpoints, since a player may be routed to a device
    // other than the Windows default. Only change sessions belonging to docked PIDs.
    internal sealed class SessionAudio
    {
        private readonly HashSet<string> changed = new HashSet<string>();
        internal string LastError { get; private set; }

        internal void Apply(HashSet<int> mute)
        {
            LastError = null;
            if (changed.Count == 0 && mute.Count == 0) return;
            IDevices devices = null;
            ICollection endpoints = null;
            var seen = new HashSet<string>();
            try
            {
                devices = (IDevices)new DeviceEnumerator();
                devices.EnumAudioEndpoints(0, 1, out endpoints); // render, active
                uint count;
                endpoints.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IDevice endpoint = null;
                    ISessions list = null;
                    IManager manager = null;
                    try
                    {
                        endpoints.Item(i, out endpoint);
                        var iid = typeof(IManager).GUID;
                        endpoint.Activate(ref iid, 23, IntPtr.Zero, out manager);
                        manager.GetSessionEnumerator(out list);
                        int sessions;
                        list.GetCount(out sessions);
                        for (int j = 0; j < sessions; j++)
                        {
                            object session = null;
                            try
                            {
                                list.GetSession(j, out session);
                                var control = (IControl)session;
                                uint pid;
                                int result = control.GetProcessId(out pid);
                                if (result < 0) Marshal.ThrowExceptionForHR(result);
                                if (result != 0) continue; // A shared session cannot be muted for one process alone.
                                bool shouldMute = mute.Contains((int)pid);
                                if (!shouldMute && changed.Count == 0) continue;
                                string key; control.GetSessionInstanceIdentifier(out key);
                                seen.Add(key);
                                if (!shouldMute && !changed.Contains(key)) continue;
                                var volume = (IVolume)session;
                                bool muted; volume.GetMute(out muted);
                                if (shouldMute && !muted)
                                {
                                    volume.SetMute(true, IntPtr.Zero);
                                    changed.Add(key);
                                }
                                else if (!shouldMute)
                                {
                                    if (muted) volume.SetMute(false, IntPtr.Zero);
                                    changed.Remove(key);
                                }
                            }
                            catch (COMException error) { LastError = error.Message; }
                            finally { Release(session); }
                        }
                    }
                    catch (COMException error) { LastError = error.Message; }
                    finally { Release(list); Release(manager); Release(endpoint); }
                }
                // IDs are per audio-session instance; a new stream gets a fresh ID.
                // Keep unresolved IDs on enumeration errors so restoration can retry.
                if (LastError == null) changed.IntersectWith(seen);
            }
            catch (COMException error) { LastError = error.Message; }
            finally { Release(endpoints); Release(devices); }
        }

        private static void Release(object value)
        {
            if (value != null) Marshal.ReleaseComObject(value);
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevices { void EnumAudioEndpoints(int flow, uint state, out ICollection result); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICollection { void GetCount(out uint count); void Item(uint index, out IDevice device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDevice { void Activate(ref Guid iid, uint context, IntPtr args, out IManager manager); }
        // Unused slots preserve the native Core Audio interface order.
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IManager { void GetAudioSessionControl(); void GetSimpleAudioVolume(); void GetSessionEnumerator(out ISessions list); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessions { void GetCount(out int count); void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IControl
        {
            void GetState(); void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath();
            void GetGroupingParam(); void SetGroupingParam(); void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification(); void GetSessionIdentifier();
            void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetProcessId(out uint pid);
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IVolume
        {
            void SetMasterVolume(); void GetMasterVolume();
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
    }
}
