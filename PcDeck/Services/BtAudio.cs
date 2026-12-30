using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NAudio.CoreAudioApi;

namespace PcDeck.Services
{
    public sealed class BtAudioEndpoint
    {
        public string EndpointId;
        public string Name;
        public string Address; // 12 haneli hex, iki nokta yok (bulunabilirse)
        public bool Connected;
    }

    /// <summary>
    /// Bluetooth kulaklık/hoparlörleri ses sürücüsü üzerinden bağlar/ayırır
    /// (KSPROPSETID_BtAudio ONESHOT_RECONNECT / DISCONNECT). Windows ayarlarındaki "Bağlan" ile aynı işi yapar.
    /// </summary>
    public static class BtAudio
    {
        static readonly Guid KSPROPSETID_BtAudio = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
        const uint KSPROPERTY_ONESHOT_RECONNECT = 0, KSPROPERTY_ONESHOT_DISCONNECT = 1, KSPROPERTY_TYPE_GET = 1;
        static readonly Regex AddrRx = new(@"&([0-9a-f]{12})_c", RegexOptions.IgnoreCase);

        /// <summary>Arka plan (MTA) iş parçacığında çağırın.</summary>
        public static List<BtAudioEndpoint> Enumerate()
        {
            var list = new List<BtAudioEndpoint>();
            try
            {
                using var en = new MMDeviceEnumerator();
                var raw = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                try
                {
                    foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active | DeviceState.Unplugged))
                    {
                        try
                        {
                            string ks = GetKsDeviceId(raw, d.ID);
                            if (ks == null) continue;
                            var low = ks.ToLowerInvariant();
                            if (!low.Contains("bthenum") && !low.Contains("bthhfenum")) continue;
                            var m = AddrRx.Match(ks);
                            string name;
                            try { name = d.DeviceFriendlyName; } catch { name = d.FriendlyName; }
                            list.Add(new BtAudioEndpoint
                            {
                                EndpointId = d.ID,
                                Name = name,
                                Address = m.Success ? m.Groups[1].Value.ToUpperInvariant() : null,
                                Connected = d.State == DeviceState.Active
                            });
                        }
                        catch { }
                        finally { d.Dispose(); }
                    }
                }
                finally { Marshal.ReleaseComObject(raw); }
            }
            catch { }
            return list;
        }

        public static bool Connect(string endpointId) => Send(endpointId, KSPROPERTY_ONESHOT_RECONNECT);
        public static bool Disconnect(string endpointId) => Send(endpointId, KSPROPERTY_ONESHOT_DISCONNECT);

        static string GetKsDeviceId(IMMDeviceEnumerator raw, string endpointId)
        {
            var part = GetConnectedPart(raw, endpointId, out string ksId);
            if (part != null) Marshal.ReleaseComObject(part);
            return ksId;
        }

        static IPart GetConnectedPart(IMMDeviceEnumerator raw, string endpointId, out string ksDeviceId)
        {
            ksDeviceId = null;
            if (raw.GetDevice(endpointId, out var dev) != 0 || dev == null) return null;
            try
            {
                var iid = typeof(IDeviceTopology).GUID;
                if (dev.Activate(ref iid, 0x17 /*CLSCTX_ALL*/, IntPtr.Zero, out object o) != 0) return null;
                var topo = (IDeviceTopology)o;
                if (topo.GetConnector(0, out var conn) != 0) return null;
                if (conn.GetConnectedTo(out var other) != 0 || other == null) return null;
                other.GetDeviceIdConnectedTo(out _);
                var part = (IPart)other;
                if (part.GetTopologyObject(out var otherTopo) == 0 && otherTopo != null)
                {
                    otherTopo.GetDeviceId(out ksDeviceId);
                    Marshal.ReleaseComObject(otherTopo);
                }
                Marshal.ReleaseComObject(conn);
                Marshal.ReleaseComObject(topo);
                return part;
            }
            finally { Marshal.ReleaseComObject(dev); }
        }

        static bool Send(string endpointId, uint propId)
        {
            try
            {
                var raw = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                try
                {
                    var part = GetConnectedPart(raw, endpointId, out _);
                    if (part == null) return false;
                    try
                    {
                        var iid = typeof(IKsControl).GUID;
                        if (part.Activate(0x17, ref iid, out object o) != 0) return false;
                        var ks = (IKsControl)o;
                        var prop = new KSPROPERTY { Set = KSPROPSETID_BtAudio, Id = propId, Flags = KSPROPERTY_TYPE_GET };
                        int hr = ks.KsProperty(ref prop, (uint)Marshal.SizeOf<KSPROPERTY>(), IntPtr.Zero, 0, out _);
                        Marshal.ReleaseComObject(ks);
                        return hr == 0;
                    }
                    finally { Marshal.ReleaseComObject(part); }
                }
                finally { Marshal.ReleaseComObject(raw); }
            }
            catch { return false; }
        }

        #region COM

        [StructLayout(LayoutKind.Sequential)]
        struct KSPROPERTY { public Guid Set; public uint Id; public uint Flags; }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceTopology
        {
            [PreserveSig] int GetConnectorCount(out uint count);
            [PreserveSig] int GetConnector(uint index, out IConnector connector);
            [PreserveSig] int GetSubunitCount(out uint count);
            [PreserveSig] int GetSubunit(uint index, out IntPtr subunit);
            [PreserveSig] int GetPartById(uint id, out IntPtr part);
            [PreserveSig] int GetDeviceId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("9c2c4058-23f5-41de-877a-df3af236a09e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IConnector
        {
            [PreserveSig] int GetType(out int type);
            [PreserveSig] int GetDataFlow(out int flow);
            [PreserveSig] int ConnectTo(IConnector other);
            [PreserveSig] int Disconnect();
            [PreserveSig] int IsConnected(out bool connected);
            [PreserveSig] int GetConnectedTo(out IConnector other);
            [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("AE2DE0E4-5BCA-4F2D-AA46-5D13F8FDB3A9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPart
        {
            [PreserveSig] int GetName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int GetLocalId(out uint id);
            [PreserveSig] int GetGlobalId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetPartType(out int type);
            [PreserveSig] int GetSubType(out Guid subType);
            [PreserveSig] int GetControlInterfaceCount(out uint count);
            [PreserveSig] int GetControlInterface(uint index, out IntPtr iface);
            [PreserveSig] int EnumPartsIncoming(out IntPtr parts);
            [PreserveSig] int EnumPartsOutgoing(out IntPtr parts);
            [PreserveSig] int GetTopologyObject(out IDeviceTopology topology);
            [PreserveSig] int Activate(uint clsContext, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        }

        [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IKsControl
        {
            [PreserveSig] int KsProperty(ref KSPROPERTY property, uint propertyLength, IntPtr data, uint dataLength, out uint bytesReturned);
        }

        #endregion
    }
}
