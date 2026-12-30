using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Devices.WiFi;
using Windows.Security.Credentials;

namespace PcDeck.Services
{
    public sealed class WifiNetworkItem
    {
        public string Ssid { get; set; }
        public int Bars { get; set; }
        public bool Secured { get; set; }
        public bool IsConnected { get; set; }
        internal WiFiAvailableNetwork Network;
    }

    public enum WifiConnectResult { Success, NeedPassword, BadPassword, Failed, Unsupported }

    public sealed class BtDeviceItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Address { get; set; }
        public bool Connected { get; set; }
        public uint Major { get; set; }
        public string AudioEndpointId { get; set; }
        public bool CanToggle => AudioEndpointId != null;
        /// <summary>Input devices such as mice, keyboards and controllers: the device starts the connection; the computer cannot.</summary>
        public bool SelfConnects => !CanToggle && Major == 5;
    }

    public sealed class WirelessService
    {
        Radio _wifiRadio, _btRadio;
        WiFiAdapter _adapter;
        public string RadioAccess { get; private set; } = "";
        public bool WifiAccess { get; private set; }

        public event Action RadiosChanged;

        public async Task InitAsync()
        {
            try { RadioAccess = (await Radio.RequestAccessAsync()).ToString(); } catch (Exception e) { RadioAccess = e.Message; }
            await RefreshRadiosAsync();
            try
            {
                WifiAccess = await WiFiAdapter.RequestAccessAsync() == WiFiAccessStatus.Allowed;
                if (WifiAccess)
                {
                    var adapters = await WiFiAdapter.FindAllAdaptersAsync();
                    _adapter = adapters.FirstOrDefault();
                }
            }
            catch { }
        }

        async Task RefreshRadiosAsync()
        {
            try
            {
                var radios = await Radio.GetRadiosAsync();
                var wifi = radios.FirstOrDefault(r => r.Kind == RadioKind.WiFi);
                var bt = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
                if (wifi != null && wifi != _wifiRadio) { _wifiRadio = wifi; wifi.StateChanged += (_, _) => RadiosChanged?.Invoke(); }
                if (bt != null && bt != _btRadio) { _btRadio = bt; bt.StateChanged += (_, _) => RadiosChanged?.Invoke(); }
            }
            catch { }
        }

        public bool? WifiOn => _wifiRadio == null ? null : _wifiRadio.State == RadioState.On;
        public bool? BtOn => _btRadio == null ? null : _btRadio.State == RadioState.On;

        public async Task<bool> SetWifiAsync(bool on)
        {
            if (_wifiRadio == null) await RefreshRadiosAsync();
            if (_wifiRadio == null) return false;
            try { return await _wifiRadio.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; } catch { return false; }
        }

        public async Task<bool> SetBtAsync(bool on)
        {
            if (_btRadio == null) await RefreshRadiosAsync();
            if (_btRadio == null) return false;
            try { return await _btRadio.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; } catch { return false; }
        }

        public async Task<(string ssid, int bars)> GetCurrentWifiAsync()
        {
            try
            {
                if (_adapter == null) return (null, 0);
                var profile = await _adapter.NetworkAdapter.GetConnectedProfileAsync();
                if (profile == null || !profile.IsWlanConnectionProfile) return (null, 0);
                return (profile.WlanConnectionProfileDetails.GetConnectedSsid(), profile.GetSignalBars() ?? 0);
            }
            catch { return (null, 0); }
        }

        public async Task<List<WifiNetworkItem>> ScanAsync()
        {
            var result = new List<WifiNetworkItem>();
            if (_adapter == null) return result;
            try
            {
                await _adapter.ScanAsync();
                var (current, _) = await GetCurrentWifiAsync();
                foreach (var g in _adapter.NetworkReport.AvailableNetworks.Where(n => !string.IsNullOrWhiteSpace(n.Ssid)).GroupBy(n => n.Ssid))
                {
                    var best = g.OrderByDescending(n => n.SignalBars).First();
                    result.Add(new WifiNetworkItem
                    {
                        Ssid = best.Ssid,
                        Bars = best.SignalBars,
                        Secured = best.SecuritySettings.NetworkAuthenticationType is not (Windows.Networking.Connectivity.NetworkAuthenticationType.Open80211 or Windows.Networking.Connectivity.NetworkAuthenticationType.None),
                        IsConnected = best.Ssid == current,
                        Network = best
                    });
                }
            }
            catch { }
            return result.OrderByDescending(n => n.IsConnected).ThenByDescending(n => n.Bars).ThenBy(n => n.Ssid).ToList();
        }

        // Connecting goes through Windows Wi-Fi profiles (netsh): WinRT ConnectAsync can fail silently in desktop/administrator
        // processes; the profile route is the same one Windows settings use.
        public async Task<WifiConnectResult> ConnectAsync(WifiNetworkItem item, string password = null)
        {
            if (item == null || string.IsNullOrEmpty(item.Ssid)) return WifiConnectResult.Failed;
            string ssid = item.Ssid;
            if (ssid.Contains('"')) return WifiConnectResult.Unsupported;
            var (auth, enc) = ProfileSecurity(item);
            try
            {
                if (string.IsNullOrEmpty(password))
                {
                    if (await HasProfileAsync(ssid))
                    {
                        if (await ConnectProfileAsync(ssid)) return WifiConnectResult.Success;
                        return auth == "open" ? WifiConnectResult.Failed : WifiConnectResult.NeedPassword; // the saved password may have changed
                    }
                    if (auth == null) return WifiConnectResult.Unsupported;
                    if (auth != "open") return WifiConnectResult.NeedPassword;
                    if (!await AddProfileAsync(ssid, auth, enc, null)) return WifiConnectResult.Failed;
                    return await ConnectProfileAsync(ssid) ? WifiConnectResult.Success : WifiConnectResult.Failed;
                }
                if (auth == null || auth == "open") return WifiConnectResult.Unsupported;
                if (!await AddProfileAsync(ssid, auth, enc, password)) return WifiConnectResult.Failed;
                if (await ConnectProfileAsync(ssid)) return WifiConnectResult.Success;
                await NetshAsync($"wlan delete profile name=\"{ssid}\""); // do not keep a password that does not work
                return WifiConnectResult.BadPassword;
            }
            catch { return WifiConnectResult.Failed; }
        }

        /// <summary>netsh profile type; null for unsupported ones (enterprise etc.).</summary>
        static (string auth, string enc) ProfileSecurity(WifiNetworkItem item)
        {
            var s = item.Network?.SecuritySettings;
            if (s == null) return (item.Secured ? "WPA2PSK" : "open", item.Secured ? "AES" : "none");
            string enc = s.NetworkEncryptionType switch
            {
                Windows.Networking.Connectivity.NetworkEncryptionType.Tkip => "TKIP",
                Windows.Networking.Connectivity.NetworkEncryptionType.None => "none",
                _ => "AES"
            };
            return s.NetworkAuthenticationType switch
            {
                Windows.Networking.Connectivity.NetworkAuthenticationType.Open80211 or Windows.Networking.Connectivity.NetworkAuthenticationType.None => ("open", "none"),
                Windows.Networking.Connectivity.NetworkAuthenticationType.RsnaPsk => ("WPA2PSK", enc),
                Windows.Networking.Connectivity.NetworkAuthenticationType.WpaPsk => ("WPAPSK", enc),
                Windows.Networking.Connectivity.NetworkAuthenticationType.Wpa3Sae => ("WPA3SAE", "AES"),
                _ => (null, null)
            };
        }

        static Task<int> NetshAsync(string args) => Task.Run(() =>
        {
            try
            {
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("netsh.exe", args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
                });
                p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return -1; }
                return p.ExitCode;
            }
            catch { return -1; }
        });

        static async Task<bool> HasProfileAsync(string ssid) => await NetshAsync($"wlan show profile name=\"{ssid}\"") == 0;

        async Task<bool> ConnectProfileAsync(string ssid)
        {
            if (await NetshAsync($"wlan connect name=\"{ssid}\" ssid=\"{ssid}\"") != 0) return false;
            // wait for the connection to be established
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(1000);
                var (cur, _) = await GetCurrentWifiAsync();
                if (cur == ssid) return true;
            }
            return false;
        }

        static async Task<bool> AddProfileAsync(string ssid, string auth, string enc, string password)
        {
            static string X(string v) => System.Security.SecurityElement.Escape(v);
            string hex = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(ssid));
            string key = password == null ? "" :
                $"<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>{X(password)}</keyMaterial></sharedKey>";
            string xml = "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\">" +
                $"<name>{X(ssid)}</name><SSIDConfig><SSID><hex>{hex}</hex><name>{X(ssid)}</name></SSID></SSIDConfig>" +
                "<connectionType>ESS</connectionType><connectionMode>auto</connectionMode>" +
                $"<MSM><security><authEncryption><authentication>{auth}</authentication><encryption>{enc}</encryption><useOneX>false</useOneX></authEncryption>{key}</security></MSM></WLANProfile>";
            // The password stays in a temporary file only until netsh has read it
            string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pcdeck-wlan-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                await System.IO.File.WriteAllTextAsync(file, xml);
                return await NetshAsync($"wlan add profile filename=\"{file}\" user=current") == 0;
            }
            finally { try { System.IO.File.Delete(file); } catch { } }
        }

        public void DisconnectWifi() { try { _adapter?.Disconnect(); } catch { } }

        /// <summary>Guess from the name if the device class cannot be read (for the icon).</summary>
        static uint GuessMajor(string name)
        {
            var n = name.ToLowerInvariant();
            if (new[] { "mouse", "keyboard", "klavye", "fare", "controller", "gamepad", "joy" }.Any(n.Contains)) return 5;
            if (new[] { "buds", "airpods", "headphone", "headset", "kulaklık", "speaker", "hoparlör", "wh-", "wf-", "jbl", "soundcore" }.Any(n.Contains)) return 4;
            if (new[] { "phone", "iphone", "galaxy", "redmi", "pixel", "xiaomi" }.Any(n.Contains)) return 2;
            if (n.StartsWith("desktop-") || n.StartsWith("laptop-") || n.Contains(" pc")) return 1;
            return 0;
        }

        static readonly string[] BtProps = { "System.Devices.Aep.IsConnected", "System.Devices.Aep.DeviceAddress", "System.Devices.Aep.Bluetooth.Cod.Major" };

        /// <summary>Paired Bluetooth devices and their connectable audio endpoints (if any).</summary>
        public async Task<List<BtDeviceItem>> GetBtDevicesAsync()
        {
            var list = new List<BtDeviceItem>();
            try
            {
                var classic = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true), BtProps, DeviceInformationKind.AssociationEndpoint);
                var le = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), BtProps, DeviceInformationKind.AssociationEndpoint);
                foreach (var d in classic.Concat(le))
                {
                    if (string.IsNullOrWhiteSpace(d.Name)) continue;
                    var item = new BtDeviceItem
                    {
                        Id = d.Id,
                        Name = d.Name,
                        Connected = d.Properties.TryGetValue("System.Devices.Aep.IsConnected", out var c) && c is bool b && b,
                        Address = d.Properties.TryGetValue("System.Devices.Aep.DeviceAddress", out var a) ? (a as string)?.Replace(":", "").Replace("-", "").ToUpperInvariant() : null,
                        Major = d.Properties.TryGetValue("System.Devices.Aep.Bluetooth.Cod.Major", out var mj) && mj is IConvertible ? Convert.ToUInt32(mj) : 0
                    };
                    if (item.Major == 0) item.Major = GuessMajor(item.Name);
                    // The same device can appear as both classic and LE
                    var dup = list.FirstOrDefault(x => x.Name == item.Name && (x.Address == item.Address || x.Address == null || item.Address == null));
                    if (dup != null) { dup.Connected |= item.Connected; if (dup.Major == 0) dup.Major = item.Major; continue; }
                    list.Add(item);
                }

                var audio = await Task.Run(BtAudio.Enumerate);
                foreach (var dev in list)
                {
                    var ep = audio.FirstOrDefault(e => e.Address != null && e.Address == dev.Address)
                             ?? audio.FirstOrDefault(e => string.Equals(e.Name, dev.Name, StringComparison.OrdinalIgnoreCase));
                    if (ep != null)
                    {
                        dev.AudioEndpointId = ep.EndpointId;
                        if (dev.Major == 0) dev.Major = 4;
                    }
                }
            }
            catch { }
            return list.OrderByDescending(d => d.Connected).ThenByDescending(d => d.CanToggle).ThenBy(d => d.Name).ToList();
        }
    }
}
