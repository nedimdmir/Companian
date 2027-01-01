using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Companian
{
    internal enum DropVisibility { Off, Everyone, ContactsOnly }

    internal enum DropApproval { AskAlways, AutoForContacts, AutoForEveryone }

    internal enum IncomingDecision { Decline, Accept, AcceptAndTrust }

    internal sealed class DropContact
    {
        public string Name;
        public string Fingerprint;
        public string AddedAt;
    }

    internal sealed class DropPeer
    {
        public string Fingerprint;
        public string Alias;
        public string DeviceModel;
        public string DeviceType;
        public string Ip;
        public int Port;
        public string Protocol;
        public bool AllowHttpFallback;
        public DateTime LastSeen;
    }

    internal sealed class DropSharedFile
    {
        public string Id;
        public string FilePath;
        public string FileName;
        public long Size;
    }

    internal sealed class IncomingTransferRequest
    {
        public string SenderName;
        public string SenderDevice;
        public string SenderIp;
        public string Fingerprint;
        public bool IsTrusted;
        public List<string> FileNames;
        public long TotalBytes;
        public string TextPreview;
    }

    internal sealed class DropConfig
    {
        public string DeviceName;
        public DropVisibility Visibility;
        public DropApproval Approval;
        public string Pin;
        public string SaveDir;
        public bool EnableLanDiscovery;
        public List<DropContact> Contacts = new List<DropContact>();
    }

    internal sealed class HotspotStatus
    {
        public bool Available;
        public bool Active;
        public string Ssid;
        public string Passphrase;
        public string Error;
    }

    internal static class DropContactStore
    {
        public static string FilePath
        {
            get { return Path.Combine(Settings.Dir, "drop-contacts.json"); }
        }

        public static List<DropContact> Load()
        {
            List<DropContact> list = new List<DropContact>();
            try
            {
                if (!File.Exists(FilePath)) return list;
                string json = File.ReadAllText(FilePath, Encoding.UTF8);
                object root = new JavaScriptSerializer().DeserializeObject(json);
                IList items = root as IList;
                if (items == null) return list;
                foreach (object item in items)
                {
                    IDictionary<string, object> d = item as IDictionary<string, object>;
                    if (d == null) continue;
                    string name = DropUtil.Str(d, "name");
                    string fp = DropUtil.Str(d, "fingerprint");
                    if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(fp)) continue;
                    list.Add(new DropContact
                    {
                        Name = name ?? "",
                        Fingerprint = fp ?? "",
                        AddedAt = DropUtil.Str(d, "addedAt") ?? ""
                    });
                }
            }
            catch (Exception) { }
            return list;
        }

        public static void Save(IList<DropContact> contacts)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                StringBuilder sb = new StringBuilder();
                sb.Append("[\r\n");
                for (int i = 0; i < contacts.Count; i++)
                {
                    DropContact c = contacts[i];
                    if (i > 0) sb.Append(",\r\n");
                    sb.Append("  { \"name\": ").Append(DropUtil.JsonStr(c.Name))
                      .Append(", \"fingerprint\": ").Append(DropUtil.JsonStr(c.Fingerprint))
                      .Append(", \"addedAt\": ").Append(DropUtil.JsonStr(c.AddedAt)).Append(" }");
                }
                if (contacts.Count > 0) sb.Append("\r\n");
                sb.Append("]\r\n");
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static class DropCert
    {
        private const string LegacyPassword = "companian";

        private static string PfxPath
        {
            get { return Path.Combine(Settings.Dir, "drop-cert.pfx"); }
        }

        private static string KeyPath
        {
            get { return Path.Combine(Settings.Dir, "drop-cert.key"); }
        }

        public static X509Certificate2 LoadOrCreate(out string fingerprintHex)
        {
            X509Certificate2 cert = null;
            string password = LoadPassword();

            try
            {
                if (File.Exists(PfxPath))
                {
                    byte[] pfxBytes = File.ReadAllBytes(PfxPath);
                    if (!string.IsNullOrEmpty(password))
                        cert = TryImport(pfxBytes, password);

                    if (cert == null)
                    {
                        // Migrate legacy fixed-password certificate to a DPAPI-protected random password.
                        using (X509Certificate2 legacy = TryImport(pfxBytes, LegacyPassword))
                        {
                            if (legacy != null && legacy.NotAfter > DateTime.UtcNow.AddDays(7))
                            {
                                password = CreateAndSavePassword();
                                byte[] reExported = legacy.Export(X509ContentType.Pfx, password);
                                SavePfx(reExported);
                                cert = TryImport(reExported, password);
                            }
                        }
                    }

                    if (cert != null && cert.NotAfter <= DateTime.UtcNow.AddDays(7))
                    {
                        cert.Dispose();
                        cert = null;
                    }
                }
            }
            catch (IOException) { cert = null; }
            catch (CryptographicException) { cert = null; }

            if (cert == null)
            {
                password = CreateAndSavePassword();
                using (RSA rsa = RSA.Create(2048))
                {
                    CertificateRequest req = new CertificateRequest(
                        "CN=Companian",
                        rsa,
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pkcs1);
                    using (X509Certificate2 raw = req.CreateSelfSigned(
                        DateTimeOffset.UtcNow.AddDays(-1),
                        DateTimeOffset.UtcNow.AddYears(5)))
                    {
                        byte[] pfx = raw.Export(X509ContentType.Pfx, password);
                        SavePfx(pfx);
                        cert = TryImport(pfx, password);
                    }
                }
            }

            using (SHA256 sha = SHA256.Create())
            {
                fingerprintHex = DropUtil.ToHex(sha.ComputeHash(cert.RawData));
            }
            return cert;
        }

        private static X509Certificate2 TryImport(byte[] pfx, string password)
        {
            try
            {
                return new X509Certificate2(
                    pfx,
                    password,
                    X509KeyStorageFlags.Exportable | X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet);
            }
            catch (CryptographicException) { return null; }
        }

        private static string LoadPassword()
        {
            try
            {
                if (!File.Exists(KeyPath)) return null;
                byte[] plain = Settings.UnprotectBytes(File.ReadAllBytes(KeyPath));
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception) { return null; }
        }

        private static string CreateAndSavePassword()
        {
            string password = DropUtil.RandomHex(32);
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                byte[] enc = Settings.ProtectBytes(Encoding.UTF8.GetBytes(password));
                File.WriteAllBytes(KeyPath, enc);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return password;
        }

        private static void SavePfx(byte[] pfx)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                File.WriteAllBytes(PfxPath, pfx);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static class DropHotspot
    {
        public static HotspotStatus Query()
        {
            string script =
                "$ErrorActionPreference='Stop';" +
                "[Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]|Out-Null;" +
                "[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]|Out-Null;" +
                "$p=[Windows.Networking.Connectivity.NetworkInformation]::GetInternetConnectionProfile();" +
                "if(-not $p){Write-Output 'NO_PROFILE';exit 0};" +
                "$m=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($p);" +
                "$c=$m.GetCurrentAccessPointConfiguration();" +
                "Write-Output ('STATE='+$m.TetheringOperationalState);" +
                "Write-Output ('SSID='+$c.Ssid);" +
                "Write-Output ('PASS='+$c.Passphrase);";
            return RunScript(script);
        }

        public static HotspotStatus SetEnabled(bool enable)
        {
            string call = enable ? "StartTetheringAsync()" : "StopTetheringAsync()";
            string script =
                "$ErrorActionPreference='Stop';" +
                "[Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]|Out-Null;" +
                "[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]|Out-Null;" +
                "$p=[Windows.Networking.Connectivity.NetworkInformation]::GetInternetConnectionProfile();" +
                "if(-not $p){Write-Output 'NO_PROFILE';exit 0};" +
                "$m=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($p);" +
                "$op=$m." + call + ";" +
                "$sw=[System.Diagnostics.Stopwatch]::StartNew();" +
                "while($op.Status -eq 'Started' -and $sw.ElapsedMilliseconds -lt 15000){Start-Sleep -Milliseconds 120};" +
                "$c=$m.GetCurrentAccessPointConfiguration();" +
                "Write-Output ('STATE='+$m.TetheringOperationalState);" +
                "Write-Output ('SSID='+$c.Ssid);" +
                "Write-Output ('PASS='+$c.Passphrase);";
            return RunScript(script);
        }

        public static void OpenWindowsSettings()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:network-mobilehotspot") { UseShellExecute = true }); }
            catch (Exception) { }
        }

        private static HotspotStatus RunScript(string script)
        {
            HotspotStatus status = new HotspotStatus();
            try
            {
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                ProcessStartInfo psi = new ProcessStartInfo(
                    Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    "-NoProfile -NonInteractive -EncodedCommand " + encoded)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    string error = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(18000))
                    {
                        try { p.Kill(); } catch { }
                        status.Error = "Timeout";
                        return status;
                    }
                    if (p.ExitCode != 0)
                    {
                        status.Error = string.IsNullOrWhiteSpace(error) ? "Exit " + p.ExitCode : error.Trim();
                        return status;
                    }

                    string[] lines = output.Replace("\r\n", "\n").Split('\n');
                    foreach (string line in lines)
                    {
                        if (line == "NO_PROFILE") { status.Available = false; return status; }
                        if (line.StartsWith("STATE=", StringComparison.Ordinal))
                        {
                            status.Available = true;
                            status.Active = line.Substring(6).Trim().Equals("On", StringComparison.OrdinalIgnoreCase);
                        }
                        else if (line.StartsWith("SSID=", StringComparison.Ordinal)) status.Ssid = line.Substring(5);
                        else if (line.StartsWith("PASS=", StringComparison.Ordinal)) status.Passphrase = line.Substring(5);
                    }
                }
            }
            catch (Exception ex) { status.Error = ex.Message; }
            return status;
        }
    }

    internal sealed class DropServer : IDisposable
    {
        public const int DefaultPort = 53317;
        private const string MulticastGroup = "224.0.0.167";
        private const int BufferSize = 64 * 1024;
        private const int MaxConcurrentClients = 16;
        private const int MaxHeaders = 64;
        private const int MaxFilesPerSession = 200;
        private const int MaxPinAttempts = 5;
        private const long MaxSingleFileBytes = 4L * 1024L * 1024L * 1024L;
        private const long SizeAllowanceBytes = 64L * 1024L;
        private const long MinFreeDiskBytes = 256L * 1024L * 1024L;

        static DropServer()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        private sealed class UploadFileEntry
        {
            public string FileName;
            public long ExpectedSize;
            public string ExpectedSha;
            public string Token;
        }

        private sealed class UploadSession
        {
            public string SessionId;
            public string SenderName;
            public string SenderIp;
            public bool IsWeb;
            public DateTime CreatedUtc;
            public volatile bool Cancelled;
            public readonly Dictionary<string, UploadFileEntry> Files = new Dictionary<string, UploadFileEntry>(StringComparer.Ordinal);
        }

        private sealed class PinLockState
        {
            public int Failures;
            public DateTime LockedUntilUtc;
        }

        private sealed class WebAuthState
        {
            public string SenderName;
            public string Ip;
            public DateTime ExpiresUtc;
        }

        private readonly object stateLock = new object();
        private readonly Dictionary<string, DropPeer> peers = new Dictionary<string, DropPeer>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, UploadSession> sessions = new Dictionary<string, UploadSession>(StringComparer.Ordinal);
        private readonly Dictionary<string, PinLockState> pinLockouts = new Dictionary<string, PinLockState>(StringComparer.Ordinal);
        private readonly Dictionary<string, DateTime> registerCooldown = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly Dictionary<string, WebAuthState> webAuths = new Dictionary<string, WebAuthState>(StringComparer.Ordinal);
        private readonly List<DropSharedFile> sharedFiles = new List<DropSharedFile>();
        private readonly SemaphoreSlim clientSlots = new SemaphoreSlim(MaxConcurrentClients, MaxConcurrentClients);
        private readonly SemaphoreSlim promptLock = new SemaphoreSlim(1, 1);

        private DropConfig config = new DropConfig();
        private string sharedText = "";
        private string accessKey = DropUtil.RandomHex(16);
        private X509Certificate2 cert;
        private string fingerprint;
        private TcpListener listener;
        private UdpClient multicastClient;
        private Thread acceptThread;
        private Thread multicastThread;
        private volatile bool running;
        private volatile bool cancelOutgoing;
        private int activePort = DefaultPort;

        public Func<IncomingTransferRequest, IncomingDecision> IncomingRequestCallback;
        public Action<DropContact> ContactAutoAdded;
        public Action<string> LogMessage;
        public Action<string, int> TransferProgress;
        public Action PeersChanged;
        public Action<string, long, string> FileReceived;
        public Action<string, string> TextReceived;

        public bool IsRunning { get { return running; } }
        public int Port { get { return activePort; } }
        public string Fingerprint { get { return fingerprint ?? ""; } }
        public string AccessKey { get { lock (stateLock) return accessKey; } }

        public string RotateAccessKey()
        {
            lock (stateLock)
            {
                accessKey = DropUtil.RandomHex(16);
                webAuths.Clear();
                return accessKey;
            }
        }

        public void CancelCurrentTransfer()
        {
            cancelOutgoing = true;
            lock (stateLock)
            {
                foreach (UploadSession s in sessions.Values) s.Cancelled = true;
            }
        }

        public void SetSharedText(string text)
        {
            lock (stateLock) sharedText = text ?? "";
        }

        public string GetSharedText()
        {
            lock (stateLock) return sharedText;
        }

        public void UpdateConfig(DropConfig newConfig)
        {
            if (newConfig == null) return;
            bool startLan = false;
            bool stopLan = false;
            lock (stateLock)
            {
                string prevPin = config.Pin ?? "";
                string nextPin = (newConfig.Pin ?? "").Trim();
                bool prevLan = config.EnableLanDiscovery;
                bool nextLan = newConfig.EnableLanDiscovery;
                config = new DropConfig
                {
                    DeviceName = string.IsNullOrWhiteSpace(newConfig.DeviceName) ? Environment.MachineName : newConfig.DeviceName.Trim(),
                    Visibility = newConfig.Visibility,
                    Approval = newConfig.Approval,
                    Pin = nextPin,
                    SaveDir = string.IsNullOrWhiteSpace(newConfig.SaveDir) ? DropUtil.DefaultDownloadDir() : newConfig.SaveDir.Trim(),
                    EnableLanDiscovery = nextLan,
                    Contacts = new List<DropContact>(newConfig.Contacts ?? new List<DropContact>())
                };
                if (!DropUtil.FixedTimeEquals(prevPin, nextPin))
                    webAuths.Clear();
                if (running && !prevLan && nextLan) startLan = true;
                else if (running && prevLan && !nextLan) stopLan = true;
            }
            if (startLan) { StartMulticast(); Announce(); }
            else if (stopLan) StopMulticast();
        }

        public DropConfig GetConfigSnapshot()
        {
            lock (stateLock)
            {
                return new DropConfig
                {
                    DeviceName = config.DeviceName,
                    Visibility = config.Visibility,
                    Approval = config.Approval,
                    Pin = config.Pin,
                    SaveDir = config.SaveDir,
                    EnableLanDiscovery = config.EnableLanDiscovery,
                    Contacts = new List<DropContact>(config.Contacts)
                };
            }
        }

        public void SetSharedFiles(IList<DropSharedFile> files)
        {
            lock (stateLock)
            {
                sharedFiles.Clear();
                if (files != null)
                {
                    foreach (DropSharedFile f in files)
                        if (f != null && File.Exists(f.FilePath)) sharedFiles.Add(f);
                }
            }
        }

        public List<DropSharedFile> GetSharedFilesSnapshot()
        {
            lock (stateLock) return new List<DropSharedFile>(sharedFiles);
        }

        public List<DropPeer> GetPeersSnapshot()
        {
            lock (stateLock)
            {
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-5);
                List<string> stale = new List<string>();
                foreach (KeyValuePair<string, DropPeer> kv in peers)
                    if (kv.Value.LastSeen < cutoff) stale.Add(kv.Key);
                foreach (string key in stale) peers.Remove(key);

                List<DropPeer> list = new List<DropPeer>(peers.Values);
                list.Sort(delegate(DropPeer a, DropPeer b)
                {
                    return string.Compare(a.Alias, b.Alias, StringComparison.CurrentCultureIgnoreCase);
                });
                return list;
            }
        }

        public void Start(int preferredPort)
        {
            if (running) return;
            EnsureCert();

            Exception lastErr = null;
            int[] candidates = new int[15];
            candidates[0] = preferredPort > 0 ? preferredPort : DefaultPort;
            for (int i = 1; i < 14; i++) candidates[i] = DefaultPort + i;
            candidates[14] = 0;

            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    TcpListener tl = new TcpListener(IPAddress.Any, candidates[i]);
                    tl.Start(32);
                    listener = tl;
                    activePort = ((IPEndPoint)tl.LocalEndpoint).Port;
                    lastErr = null;
                    break;
                }
                catch (SocketException ex) { lastErr = ex; }
            }

            if (listener == null) throw lastErr ?? new IOException("Unable to bind TCP listener.");

            lock (stateLock)
            {
                if (string.IsNullOrEmpty(accessKey)) accessKey = DropUtil.RandomHex(16);
            }
            DropConfig cfg = GetConfigSnapshot();
            DropUtil.CleanupStalePartFiles(cfg.SaveDir);
            running = true;
            acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "Companian Drop Accept" };
            acceptThread.Start();

            if (cfg.EnableLanDiscovery)
            {
                StartMulticast();
                Announce();
            }
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch { }
            listener = null;
            StopMulticast();
            lock (stateLock)
            {
                foreach (UploadSession s in sessions.Values) s.Cancelled = true;
                sessions.Clear();
                peers.Clear();
                webAuths.Clear();
                registerCooldown.Clear();
            }
        }

        private void StopMulticast()
        {
            try { if (multicastClient != null) multicastClient.Close(); } catch { }
            multicastClient = null;
        }

        public void Dispose()
        {
            Stop();
            if (cert != null) { cert.Dispose(); cert = null; }
            clientSlots.Dispose();
            promptLock.Dispose();
        }

        private void EnsureCert()
        {
            if (cert != null) return;
            cert = DropCert.LoadOrCreate(out fingerprint);
        }

        public static List<string> GetLanIps()
        {
            List<string> hotspot = new List<string>();
            List<string> lan = new List<string>();
            List<string> other = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    foreach (UnicastIPAddressInformation uni in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (uni.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = uni.Address.ToString();
                        if (ip.StartsWith("127.", StringComparison.Ordinal) ||
                            ip.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                        if (ip.StartsWith("192.168.137.", StringComparison.Ordinal)) hotspot.Add(ip);
                        else if (DropUtil.IsPrivateIpv4(ip)) lan.Add(ip);
                        else other.Add(ip);
                    }
                }
            }
            catch (NetworkInformationException) { }

            List<string> result = new List<string>();
            result.AddRange(hotspot);
            result.AddRange(lan);
            result.AddRange(other);
            if (result.Count == 0) result.Add("127.0.0.1");
            return result;
        }

        // ------------------------------------------------------------------ UDP multicast discovery

        private void StartMulticast()
        {
            try
            {
                UdpClient udp = new UdpClient(AddressFamily.InterNetwork);
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, DefaultPort));
                IPAddress group = IPAddress.Parse(MulticastGroup);
                try { udp.JoinMulticastGroup(group); }
                catch (SocketException)
                {
                    foreach (string ip in GetLanIps())
                    {
                        if (ip == "127.0.0.1") continue;
                        try { udp.JoinMulticastGroup(group, IPAddress.Parse(ip)); }
                        catch (SocketException) { }
                    }
                }
                multicastClient = udp;
                multicastThread = new Thread(MulticastLoop) { IsBackground = true, Name = "Companian Drop Multicast" };
                multicastThread.Start();
            }
            catch (SocketException) { multicastClient = null; }
        }

        public void Announce()
        {
            DropConfig cfg = GetConfigSnapshot();
            if (!running || cfg.Visibility == DropVisibility.Off || !cfg.EnableLanDiscovery) return;
            UdpClient udp = multicastClient;
            if (udp == null) return;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(BuildDeviceInfoJson(cfg, true));
                udp.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Parse(MulticastGroup), DefaultPort));
            }
            catch (Exception) { }
        }

        private void MulticastLoop()
        {
            while (running && multicastClient != null)
            {
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = multicastClient.Receive(ref remote);
                    DropConfig cfg = GetConfigSnapshot();
                    if (cfg.Visibility == DropVisibility.Off || !cfg.EnableLanDiscovery) continue;
                    string remoteIp = remote.Address.ToString();
                    if (!DropUtil.IsLanIpv4(remoteIp)) continue;
                    if (data.Length > 16 * 1024) continue;

                    IDictionary<string, object> dict = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(data)) as IDictionary<string, object>;
                    if (dict == null) continue;
                    string fp = DropUtil.Str(dict, "fingerprint");
                    if (string.IsNullOrEmpty(fp) || string.Equals(fp, fingerprint, StringComparison.OrdinalIgnoreCase)) continue;

                    int port = DropUtil.IntVal(dict, "port", DefaultPort);
                    string proto = (DropUtil.Str(dict, "protocol") ?? "https").ToLowerInvariant();
                    if (!DropUtil.IsValidPeerEndpoint(proto, port)) continue;

                    DropPeer peer = new DropPeer
                    {
                        Fingerprint = fp,
                        Alias = DropUtil.Str(dict, "alias") ?? remoteIp,
                        DeviceModel = DropUtil.Str(dict, "deviceModel") ?? "",
                        DeviceType = DropUtil.Str(dict, "deviceType") ?? "device",
                        Ip = remoteIp,
                        Port = port,
                        Protocol = proto,
                        LastSeen = DateTime.UtcNow
                    };
                    RegisterPeer(peer);

                    if (DropUtil.BoolVal(dict, "announcement", false) && AllowRegisterReply(remoteIp))
                    {
                        ThreadPool.QueueUserWorkItem(delegate { RespondRegister(peer); });
                    }
                }
                catch (SocketException) { if (!running) break; }
                catch (ObjectDisposedException) { break; }
                catch (Exception) { }
            }
        }

        private bool AllowRegisterReply(string ip)
        {
            lock (stateLock)
            {
                DateTime last;
                if (registerCooldown.TryGetValue(ip, out last) && (DateTime.UtcNow - last).TotalSeconds < 10)
                    return false;
                registerCooldown[ip] = DateTime.UtcNow;
                return true;
            }
        }

        private void RespondRegister(DropPeer peer)
        {
            try
            {
                DropConfig cfg = GetConfigSnapshot();
                if (cfg.Visibility == DropVisibility.Off) return;
                if (!DropUtil.IsLanIpv4(peer.Ip) || !DropUtil.IsValidPeerEndpoint(peer.Protocol, peer.Port)) return;
                string url = peer.Protocol + "://" + peer.Ip + ":" + peer.Port + "/api/localsend/v2/register";
                byte[] body = Encoding.UTF8.GetBytes(BuildDeviceInfoJson(cfg, false));
                HttpWebRequest req = CreateWebRequest(url, "POST", 4000, peer.Fingerprint);
                req.ContentType = "application/json; charset=utf-8";
                req.ContentLength = body.Length;
                using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
            }
            catch (Exception) { }
        }

        private void RegisterPeer(DropPeer peer)
        {
            if (peer == null || string.IsNullOrEmpty(peer.Fingerprint)) return;
            lock (stateLock) peers[peer.Fingerprint] = peer;
            Action h = PeersChanged;
            if (h != null) h();
        }

        // ------------------------------------------------------------------ TCP Accept & TLS/HTTP Multiplexing

        private void AcceptLoop()
        {
            while (running && listener != null)
            {
                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    if (!clientSlots.Wait(0))
                    {
                        client.Close();
                        continue;
                    }
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try { HandleClient(client); }
                        finally { try { clientSlots.Release(); } catch (ObjectDisposedException) { } }
                    });
                }
                catch (SocketException) { if (!running) break; }
                catch (ObjectDisposedException) { break; }
                catch (InvalidOperationException) { break; }
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                client.ReceiveTimeout = 30000;
                client.SendTimeout = 30000;
                string remoteIp = "";
                try
                {
                    IPEndPoint ep = client.Client.RemoteEndPoint as IPEndPoint;
                    if (ep != null) remoteIp = ep.Address.ToString();

                    NetworkStream net = client.GetStream();
                    int first = net.ReadByte();
                    if (first < 0) return;

                    Stream stream = new PeekStream(net, (byte)first);
                    if (first == 0x16)
                    {
                        SslStream ssl = new SslStream(stream, false);
                        ssl.AuthenticateAsServer(cert, false, SslProtocols.Tls12, false);
                        stream = ssl;
                    }

                    using (stream)
                    {
                        ProcessHttpRequest(stream, remoteIp);
                        stream.Flush();
                    }
                    try { if (client.Connected) client.Client.Shutdown(SocketShutdown.Send); } catch { }
                }
                catch (Exception) { }
            }
        }

        private void ProcessHttpRequest(Stream stream, string remoteIp)
        {
            string requestLine = DropUtil.ReadAsciiLine(stream, 8192);
            if (string.IsNullOrEmpty(requestLine)) return;
            string[] parts = requestLine.Split(' ');
            if (parts.Length < 2) return;
            string method = parts[0].Trim().ToUpperInvariant();
            string rawTarget = parts[1].Trim();

            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string line;
            int headerCount = 0;
            while (!string.IsNullOrEmpty(line = DropUtil.ReadAsciiLine(stream, 8192)))
            {
                if (++headerCount > MaxHeaders)
                {
                    WriteJson(stream, 431, "Request Header Fields Too Large", "{\"message\":\"too many headers\"}");
                    return;
                }
                int colon = line.IndexOf(':');
                if (colon > 0) headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
            }

            string path = rawTarget;
            string query = "";
            int q = rawTarget.IndexOf('?');
            if (q >= 0) { path = rawTarget.Substring(0, q); query = rawTarget.Substring(q + 1); }
            Dictionary<string, string> qs = DropUtil.ParseQuery(query);
            Dictionary<string, string> cookies = DropUtil.ParseCookies(DropUtil.GetHeader(headers, "Cookie"));
            Stream body = CreateBodyStream(stream, headers);

            DropConfig cfg = GetConfigSnapshot();
            if (cfg.Visibility == DropVisibility.Off)
            {
                WriteJson(stream, 403, "Forbidden", "{\"message\":\"disabled\"}");
                return;
            }

            // ---------------- LocalSend v2 API ----------------
            if (method == "GET" && path == "/api/localsend/v2/info")
            {
                WriteJson(stream, 200, "OK", BuildDeviceInfoJson(cfg, false));
                return;
            }
            if (method == "POST" && path == "/api/localsend/v2/register")
            {
                string text = DropUtil.ReadUtf8Bounded(body, 64 * 1024);
                HandleRegister(text, remoteIp);
                WriteJson(stream, 200, "OK", BuildDeviceInfoJson(cfg, false));
                return;
            }
            if (method == "POST" && path == "/api/localsend/v2/prepare-upload")
            {
                string text = DropUtil.ReadUtf8Bounded(body, 2 * 1024 * 1024);
                HandlePrepareUpload(stream, cfg, text, qs, headers, remoteIp);
                return;
            }
            if (method == "POST" && path == "/api/localsend/v2/upload")
            {
                HandleUpload(stream, body, qs, headers, false);
                return;
            }
            if (method == "POST" && path == "/api/localsend/v2/cancel")
            {
                string sid = DropUtil.Get(qs, "sessionId");
                if (!string.IsNullOrEmpty(sid))
                {
                    lock (stateLock)
                    {
                        UploadSession s;
                        if (sessions.TryGetValue(sid, out s)) { s.Cancelled = true; sessions.Remove(sid); }
                    }
                }
                WriteJson(stream, 200, "OK", "{}");
                return;
            }

            // ---------------- Zero-install mobile Web Drop (QR AccessKey + CSRF protected) ----------------
            if (!IsSameOriginOrNone(headers))
            {
                WriteJson(stream, 403, "Forbidden", "{\"message\":\"cross-origin blocked\"}");
                return;
            }

            string keyFromQuery = DropUtil.Get(qs, "k");
            string keyFromCookie = DropUtil.Get(cookies, "companian_k");
            string keyFromHeader = DropUtil.GetHeader(headers, "X-Drop-Key");
            string expectedKey = AccessKey;
            bool keyValid = DropUtil.FixedTimeEquals(keyFromQuery, expectedKey) ||
                            DropUtil.FixedTimeEquals(keyFromCookie, expectedKey) ||
                            DropUtil.FixedTimeEquals(keyFromHeader, expectedKey);

            if (method == "GET" && (path == "/" || path == "/index.html"))
            {
                if (!keyValid)
                {
                    WriteJson(stream, 403, "Forbidden", "{\"message\":\"scan QR code to access\"}");
                    return;
                }
                byte[] html = Encoding.UTF8.GetBytes(BuildWebAppHtml(cfg));
                string setCookie = DropUtil.FixedTimeEquals(keyFromQuery, expectedKey)
                    ? "Set-Cookie: companian_k=" + expectedKey + "; HttpOnly; SameSite=Strict; Path=/\r\n"
                    : "";
                WriteResponse(stream, 200, "OK", "text/html; charset=utf-8", html, setCookie);
                return;
            }

            if (path.StartsWith("/web/", StringComparison.Ordinal))
            {
                if (!keyValid)
                {
                    WriteJson(stream, 403, "Forbidden", "{\"message\":\"invalid access key\"}");
                    return;
                }
                if (method == "GET" && path == "/web/info")
                {
                    string json = "{" +
                        "\"name\":" + DropUtil.JsonStr(cfg.DeviceName) + "," +
                        "\"visibility\":" + DropUtil.JsonStr(cfg.Visibility.ToString()) + "," +
                        "\"pinRequired\":" + (!string.IsNullOrEmpty(cfg.Pin) ? "true" : "false") + "," +
                        "\"sharedCount\":" + GetSharedFilesSnapshot().Count.ToString(CultureInfo.InvariantCulture) +
                        "}";
                    WriteJson(stream, 200, "OK", json);
                    return;
                }
                if (method == "POST" && path == "/web/auth")
                {
                    HandleWebAuth(stream, cfg, DropUtil.ReadUtf8Bounded(body, 8192), remoteIp);
                    return;
                }
                if (method == "GET" && path == "/web/files")
                {
                    if (!CheckWebAuthorized(stream, cfg, qs, headers, cookies, remoteIp)) return;
                    List<DropSharedFile> files = GetSharedFilesSnapshot();
                    StringBuilder sb = new StringBuilder("[");
                    for (int i = 0; i < files.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append("{\"id\":").Append(DropUtil.JsonStr(files[i].Id))
                          .Append(",\"name\":").Append(DropUtil.JsonStr(files[i].FileName))
                          .Append(",\"size\":").Append(files[i].Size.ToString(CultureInfo.InvariantCulture)).Append('}');
                    }
                    sb.Append(']');
                    WriteJson(stream, 200, "OK", sb.ToString());
                    return;
                }
                if (method == "GET" && path == "/web/download-all.zip")
                {
                    if (!CheckWebAuthorized(stream, cfg, qs, headers, cookies, remoteIp)) return;
                    HandleWebDownloadAllZip(stream);
                    return;
                }
                if (method == "GET" && path.StartsWith("/web/download/", StringComparison.Ordinal))
                {
                    if (!CheckWebAuthorized(stream, cfg, qs, headers, cookies, remoteIp)) return;
                    HandleWebDownload(stream, path.Substring("/web/download/".Length));
                    return;
                }
                if (method == "GET" && path == "/web/text")
                {
                    if (!CheckWebAuthorized(stream, cfg, qs, headers, cookies, remoteIp)) return;
                    WriteJson(stream, 200, "OK", "{\"text\":" + DropUtil.JsonStr(GetSharedText()) + "}");
                    return;
                }
                if (method == "POST" && path == "/web/text")
                {
                    HandleWebText(stream, cfg, DropUtil.ReadUtf8Bounded(body, 128 * 1024), qs, headers, cookies, remoteIp);
                    return;
                }
                if (method == "POST" && path == "/web/prepare")
                {
                    HandleWebPrepare(stream, cfg, DropUtil.ReadUtf8Bounded(body, 512 * 1024), qs, headers, cookies, remoteIp);
                    return;
                }
                if (method == "POST" && path == "/web/upload")
                {
                    HandleUpload(stream, body, qs, headers, true);
                    return;
                }
            }

            WriteJson(stream, 404, "Not Found", "{\"message\":\"not found\"}");
        }

        private static bool IsSameOriginOrNone(Dictionary<string, string> headers)
        {
            string origin = DropUtil.GetHeader(headers, "Origin");
            if (string.IsNullOrEmpty(origin)) return true;
            if (string.Equals(origin, "null", StringComparison.OrdinalIgnoreCase)) return false;
            string host = DropUtil.GetHeader(headers, "Host");
            if (string.IsNullOrEmpty(host)) return false;
            Uri uri;
            if (!Uri.TryCreate(origin, UriKind.Absolute, out uri)) return false;
            return string.Equals(uri.Authority, host, StringComparison.OrdinalIgnoreCase);
        }

        private bool IsIpLockedOut(string ip)
        {
            lock (stateLock)
            {
                PinLockState st;
                if (!pinLockouts.TryGetValue(ip, out st)) return false;
                if (st.LockedUntilUtc > DateTime.UtcNow) return true;
                if (st.LockedUntilUtc != DateTime.MinValue)
                {
                    pinLockouts.Remove(ip);
                }
                return false;
            }
        }

        private void RecordPinResult(string ip, bool success)
        {
            lock (stateLock)
            {
                if (success)
                {
                    pinLockouts.Remove(ip);
                    return;
                }
                PinLockState st;
                if (!pinLockouts.TryGetValue(ip, out st))
                {
                    st = new PinLockState();
                    pinLockouts[ip] = st;
                }
                st.Failures++;
                if (st.Failures >= MaxPinAttempts)
                    st.LockedUntilUtc = DateTime.UtcNow.AddSeconds(60);
            }
        }

        private bool VerifyPin(Stream stream, DropConfig cfg, string suppliedPin, string senderName, string remoteIp)
        {
            if (string.IsNullOrEmpty(cfg.Pin)) return true;
            if (IsIpLockedOut(remoteIp))
            {
                Log(Lang.F("dr_blocked_rate", remoteIp));
                WriteJson(stream, 429, "Too Many Requests", "{\"message\":\"too many attempts\"}");
                return false;
            }
            if (!DropUtil.FixedTimeEquals(suppliedPin ?? "", cfg.Pin))
            {
                RecordPinResult(remoteIp, false);
                Log(Lang.F("dr_blocked_pin", senderName));
                WriteJson(stream, 401, "Unauthorized", "{\"message\":\"invalid pin\"}");
                return false;
            }
            RecordPinResult(remoteIp, true);
            return true;
        }

        private string GetWebAuthSender(Dictionary<string, string> cookies, string remoteIp)
        {
            string token = DropUtil.Get(cookies, "companian_auth");
            if (string.IsNullOrEmpty(token)) return null;
            lock (stateLock)
            {
                WebAuthState st;
                if (!webAuths.TryGetValue(token, out st)) return null;
                if (st.ExpiresUtc < DateTime.UtcNow || !string.Equals(st.Ip, remoteIp, StringComparison.Ordinal))
                {
                    webAuths.Remove(token);
                    return null;
                }
                return st.SenderName;
            }
        }

        private void HandleWebAuth(Stream stream, DropConfig cfg, string json, string remoteIp)
        {
            IDictionary<string, object> root;
            try { root = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>; }
            catch (Exception) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid json\"}"); return; }
            if (root == null) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid json\"}"); return; }

            string senderName = DropUtil.Str(root, "senderName") ?? "";
            string pin = DropUtil.Str(root, "pin") ?? "";
            if (!VerifyPin(stream, cfg, pin, string.IsNullOrEmpty(senderName) ? remoteIp : senderName, remoteIp)) return;

            if (cfg.Visibility == DropVisibility.ContactsOnly && !IsTrustedWebName(cfg, senderName))
            {
                Log(Lang.F("dr_blocked_contact", senderName, remoteIp));
                WriteJson(stream, 403, "Forbidden", "{\"message\":\"contacts only\"}");
                return;
            }

            string authToken = DropUtil.RandomHex(16);
            lock (stateLock)
            {
                webAuths[authToken] = new WebAuthState
                {
                    SenderName = string.IsNullOrWhiteSpace(senderName) ? remoteIp : senderName.Trim(),
                    Ip = remoteIp,
                    ExpiresUtc = DateTime.UtcNow.AddMinutes(30)
                };
            }
            string cookie = "Set-Cookie: companian_auth=" + authToken + "; HttpOnly; SameSite=Strict; Path=/\r\n";
            WriteResponse(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"), cookie);
        }

        private bool CheckWebAuthorized(
            Stream stream, DropConfig cfg, Dictionary<string, string> qs,
            Dictionary<string, string> headers, Dictionary<string, string> cookies, string remoteIp)
        {
            string authSender = GetWebAuthSender(cookies, remoteIp);
            if (authSender != null)
            {
                if (cfg.Visibility == DropVisibility.ContactsOnly && !IsTrustedWebName(cfg, authSender))
                {
                    WriteJson(stream, 403, "Forbidden", "{\"message\":\"contacts only\"}");
                    return false;
                }
                return true;
            }

            string pin = DropUtil.GetHeader(headers, "X-Drop-Pin");
            if (string.IsNullOrEmpty(pin)) pin = DropUtil.Get(qs, "pin");
            string name = DropUtil.Get(qs, "name");
            if (!VerifyPin(stream, cfg, pin, string.IsNullOrEmpty(name) ? remoteIp : name, remoteIp)) return false;

            if (cfg.Visibility == DropVisibility.ContactsOnly && !IsTrustedWebName(cfg, name))
            {
                WriteJson(stream, 403, "Forbidden", "{\"message\":\"contacts only\"}");
                return false;
            }
            return true;
        }

        private void HandleRegister(string json, string remoteIp)
        {
            try
            {
                if (!DropUtil.IsLanIpv4(remoteIp)) return;
                IDictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>;
                if (d == null) return;
                string fp = DropUtil.Str(d, "fingerprint");
                if (string.IsNullOrEmpty(fp) || string.Equals(fp, fingerprint, StringComparison.OrdinalIgnoreCase)) return;

                int port = DropUtil.IntVal(d, "port", DefaultPort);
                string proto = (DropUtil.Str(d, "protocol") ?? "https").ToLowerInvariant();
                if (!DropUtil.IsValidPeerEndpoint(proto, port)) return;

                RegisterPeer(new DropPeer
                {
                    Fingerprint = fp,
                    Alias = DropUtil.Str(d, "alias") ?? remoteIp,
                    DeviceModel = DropUtil.Str(d, "deviceModel") ?? "",
                    DeviceType = DropUtil.Str(d, "deviceType") ?? "device",
                    Ip = remoteIp,
                    Port = port,
                    Protocol = proto,
                    LastSeen = DateTime.UtcNow
                });
            }
            catch (Exception) { }
        }

        private void HandlePrepareUpload(
            Stream stream, DropConfig cfg, string json,
            Dictionary<string, string> qs, Dictionary<string, string> headers, string remoteIp)
        {
            IDictionary<string, object> root;
            try { root = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>; }
            catch (Exception) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid json\"}"); return; }
            if (root == null) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid json\"}"); return; }

            IDictionary<string, object> info = DropUtil.Obj(root, "info");
            IDictionary<string, object> filesObj = DropUtil.Obj(root, "files");
            if (filesObj == null || filesObj.Count == 0) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"no files\"}"); return; }
            if (filesObj.Count > MaxFilesPerSession) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"too many files\"}"); return; }

            string senderName = info != null ? (DropUtil.Str(info, "alias") ?? remoteIp) : remoteIp;
            string senderModel = info != null ? (DropUtil.Str(info, "deviceModel") ?? "") : "";
            string senderFp = info != null ? (DropUtil.Str(info, "fingerprint") ?? "") : "";
            string pin = DropUtil.GetHeader(headers, "X-Drop-Pin");
            if (string.IsNullOrEmpty(pin)) pin = DropUtil.Get(qs, "pin");

            if (!VerifyPin(stream, cfg, pin, senderName, remoteIp)) return;

            // LocalSend v2 strictly trusts cryptographic fingerprints — alias spoofing cannot bypass this.
            bool trusted = IsTrustedFingerprint(cfg, senderFp);
            if (cfg.Visibility == DropVisibility.ContactsOnly && !trusted)
            {
                Log(Lang.F("dr_blocked_contact", senderName, remoteIp));
                WriteJson(stream, 403, "Forbidden", "{\"message\":\"contacts only\"}");
                return;
            }

            // Detect standard LocalSend text-only share (single text/plain with preview).
            if (filesObj.Count == 1)
            {
                foreach (KeyValuePair<string, object> kv in filesObj)
                {
                    IDictionary<string, object> f = kv.Value as IDictionary<string, object>;
                    if (f == null) continue;
                    string ft = DropUtil.Str(f, "fileType") ?? "";
                    string preview = DropUtil.Str(f, "preview");
                    if (ft.Equals("text/plain", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(preview))
                    {
                        bool busy;
                        if (!ApproveTransfer(cfg, senderName, senderModel, remoteIp, senderFp, trusted,
                            new List<string> { "text/plain" }, Encoding.UTF8.GetByteCount(preview), preview, false, out busy))
                        {
                            if (busy) WriteJson(stream, 429, "Too Many Requests", "{\"message\":\"prompt busy\"}");
                            else { Log(Lang.F("dr_rejected", senderName)); WriteJson(stream, 403, "Forbidden", "{\"message\":\"rejected\"}"); }
                            return;
                        }
                        NotifyTextReceived(preview, senderName);
                        WriteResponse(stream, 204, "No Content", "text/plain", new byte[0], "");
                        return;
                    }
                }
            }

            List<string> fileNames = new List<string>();
            long totalBytes = 0;
            UploadSession session = new UploadSession
            {
                SessionId = DropUtil.RandomHex(16),
                SenderName = senderName,
                SenderIp = remoteIp,
                IsWeb = false,
                CreatedUtc = DateTime.UtcNow
            };

            foreach (KeyValuePair<string, object> kv in filesObj)
            {
                IDictionary<string, object> f = kv.Value as IDictionary<string, object>;
                if (f == null) continue;
                string fid = kv.Key;
                string fname = DropUtil.SanitizeFileName(DropUtil.Str(f, "fileName") ?? "file");
                long sz = DropUtil.LongVal(f, "size", 0);
                if (sz < 0 || sz > MaxSingleFileBytes)
                {
                    WriteJson(stream, 413, "Payload Too Large", "{\"message\":\"file too large\"}");
                    return;
                }
                string sha = DropUtil.Str(f, "sha256");
                fileNames.Add(fname);
                totalBytes += sz;
                session.Files[fid] = new UploadFileEntry
                {
                    FileName = fname,
                    ExpectedSize = sz,
                    ExpectedSha = string.IsNullOrEmpty(sha) ? null : sha.ToLowerInvariant(),
                    Token = DropUtil.RandomHex(16)
                };
            }

            bool promptBusy;
            if (!ApproveTransfer(cfg, senderName, senderModel, remoteIp, senderFp, trusted, fileNames, totalBytes, null, false, out promptBusy))
            {
                if (promptBusy) WriteJson(stream, 429, "Too Many Requests", "{\"message\":\"prompt busy\"}");
                else { Log(Lang.F("dr_rejected", senderName)); WriteJson(stream, 403, "Forbidden", "{\"message\":\"rejected\"}"); }
                return;
            }

            lock (stateLock)
            {
                PruneSessionsLocked();
                sessions[session.SessionId] = session;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("{\"sessionId\":").Append(DropUtil.JsonStr(session.SessionId)).Append(",\"files\":{");
            bool first = true;
            foreach (KeyValuePair<string, UploadFileEntry> kv in session.Files)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append(DropUtil.JsonStr(kv.Key)).Append(':').Append(DropUtil.JsonStr(kv.Value.Token));
            }
            sb.Append("}}");
            WriteJson(stream, 200, "OK", sb.ToString());
        }

        private void HandleWebPrepare(
            Stream stream, DropConfig cfg, string json,
            Dictionary<string, string> qs, Dictionary<string, string> headers,
            Dictionary<string, string> cookies, string remoteIp)
        {
            IDictionary<string, object> root;
            try { root = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>; }
            catch (Exception) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid json\"}"); return; }
            if (root == null) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid json\"}"); return; }

            string authSender = GetWebAuthSender(cookies, remoteIp);
            string senderName = DropUtil.Str(root, "senderName");
            if (string.IsNullOrWhiteSpace(senderName)) senderName = authSender ?? remoteIp;
            string pin = DropUtil.Str(root, "pin");
            if (string.IsNullOrEmpty(pin)) pin = DropUtil.GetHeader(headers, "X-Drop-Pin");
            if (string.IsNullOrEmpty(pin)) pin = DropUtil.Get(qs, "pin");

            if (authSender == null && !VerifyPin(stream, cfg, pin, senderName, remoteIp)) return;

            bool trusted = IsTrustedWebName(cfg, senderName);
            if (cfg.Visibility == DropVisibility.ContactsOnly && !trusted)
            {
                Log(Lang.F("dr_blocked_contact", senderName, remoteIp));
                WriteJson(stream, 403, "Forbidden", "{\"message\":\"contacts only\"}");
                return;
            }

            IList files = root.ContainsKey("files") ? root["files"] as IList : null;
            if (files == null || files.Count == 0 || files.Count > MaxFilesPerSession)
            {
                WriteJson(stream, 400, "Bad Request", "{\"message\":\"no files\"}");
                return;
            }

            string sid = DropUtil.RandomHex(16);
            UploadSession session = new UploadSession
            {
                SessionId = sid,
                SenderName = senderName,
                SenderIp = remoteIp,
                IsWeb = true,
                CreatedUtc = DateTime.UtcNow
            };
            List<string> fileNames = new List<string>();
            long totalBytes = 0;

            for (int i = 0; i < files.Count; i++)
            {
                IDictionary<string, object> f = files[i] as IDictionary<string, object>;
                if (f == null) continue;
                string fid = "f" + (i + 1).ToString(CultureInfo.InvariantCulture);
                string fname = DropUtil.SanitizeFileName(DropUtil.Str(f, "name") ?? "file");
                long sz = DropUtil.LongVal(f, "size", 0);
                if (sz < 0 || sz > MaxSingleFileBytes)
                {
                    WriteJson(stream, 413, "Payload Too Large", "{\"message\":\"file too large\"}");
                    return;
                }
                fileNames.Add(fname);
                totalBytes += sz;
                session.Files[fid] = new UploadFileEntry
                {
                    FileName = fname,
                    ExpectedSize = sz,
                    Token = DropUtil.RandomHex(16)
                };
            }
            if (fileNames.Count == 0) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"no files\"}"); return; }

            bool promptBusy;
            if (!ApproveTransfer(cfg, senderName, "Web Browser", remoteIp, "", trusted, fileNames, totalBytes, null, true, out promptBusy))
            {
                if (promptBusy) WriteJson(stream, 429, "Too Many Requests", "{\"message\":\"prompt busy\"}");
                else { Log(Lang.F("dr_rejected", senderName)); WriteJson(stream, 403, "Forbidden", "{\"message\":\"rejected\"}"); }
                return;
            }

            lock (stateLock)
            {
                PruneSessionsLocked();
                sessions[sid] = session;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("{\"sessionId\":").Append(DropUtil.JsonStr(sid)).Append(",\"files\":{");
            bool first = true;
            foreach (KeyValuePair<string, UploadFileEntry> kv in session.Files)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append(DropUtil.JsonStr(kv.Key)).Append(':').Append(DropUtil.JsonStr(kv.Value.Token));
            }
            sb.Append("}}");
            WriteJson(stream, 200, "OK", sb.ToString());
        }

        private void HandleWebText(
            Stream stream, DropConfig cfg, string json,
            Dictionary<string, string> qs, Dictionary<string, string> headers,
            Dictionary<string, string> cookies, string remoteIp)
        {
            IDictionary<string, object> root;
            try { root = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>; }
            catch (Exception) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid json\"}"); return; }
            if (root == null) { WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid json\"}"); return; }

            string text = DropUtil.Str(root, "text") ?? "";
            if (text.Length == 0 || text.Length > 64 * 1024)
            {
                WriteJson(stream, 400, "Bad Request", "{\"message\":\"invalid text\"}");
                return;
            }

            string authSender = GetWebAuthSender(cookies, remoteIp);
            string senderName = DropUtil.Str(root, "senderName");
            if (string.IsNullOrWhiteSpace(senderName)) senderName = authSender ?? remoteIp;
            string pin = DropUtil.Str(root, "pin");
            if (string.IsNullOrEmpty(pin)) pin = DropUtil.GetHeader(headers, "X-Drop-Pin");
            if (string.IsNullOrEmpty(pin)) pin = DropUtil.Get(qs, "pin");

            if (authSender == null && !VerifyPin(stream, cfg, pin, senderName, remoteIp)) return;

            bool trusted = IsTrustedWebName(cfg, senderName);
            if (cfg.Visibility == DropVisibility.ContactsOnly && !trusted)
            {
                Log(Lang.F("dr_blocked_contact", senderName, remoteIp));
                WriteJson(stream, 403, "Forbidden", "{\"message\":\"contacts only\"}");
                return;
            }

            bool promptBusy;
            if (!ApproveTransfer(cfg, senderName, "Web Browser", remoteIp, "", trusted,
                new List<string> { "text/plain" }, Encoding.UTF8.GetByteCount(text), text, true, out promptBusy))
            {
                if (promptBusy) WriteJson(stream, 429, "Too Many Requests", "{\"message\":\"prompt busy\"}");
                else { Log(Lang.F("dr_rejected", senderName)); WriteJson(stream, 403, "Forbidden", "{\"message\":\"rejected\"}"); }
                return;
            }

            NotifyTextReceived(text, senderName);
            WriteJson(stream, 200, "OK", "{\"ok\":true}");
        }

        private bool ApproveTransfer(
            DropConfig cfg, string senderName, string senderDevice, string senderIp,
            string senderFp, bool trusted, List<string> fileNames, long totalBytes,
            string textPreview, bool isWeb, out bool promptBusy)
        {
            promptBusy = false;
            if (cfg.Approval == DropApproval.AutoForEveryone) return true;
            // On Web Drop, require a PIN in addition to contact name before auto-accepting.
            if (cfg.Approval == DropApproval.AutoForContacts && trusted && (!isWeb || !string.IsNullOrEmpty(cfg.Pin)))
                return true;

            Func<IncomingTransferRequest, IncomingDecision> cb = IncomingRequestCallback;
            if (cb == null) return false;

            if (!promptLock.Wait(2000))
            {
                promptBusy = true;
                return false;
            }
            try
            {
                IncomingTransferRequest req = new IncomingTransferRequest
                {
                    SenderName = senderName,
                    SenderDevice = senderDevice,
                    SenderIp = senderIp,
                    Fingerprint = senderFp,
                    IsTrusted = trusted,
                    FileNames = fileNames,
                    TotalBytes = totalBytes,
                    TextPreview = textPreview
                };
                IncomingDecision dec = cb(req);
                if (dec == IncomingDecision.Decline) return false;
                if (dec == IncomingDecision.AcceptAndTrust && !trusted)
                {
                    DropContact contact = new DropContact
                    {
                        Name = senderName,
                        Fingerprint = senderFp ?? "",
                        AddedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                    };
                    lock (stateLock) config.Contacts.Add(contact);
                    Action<DropContact> added = ContactAutoAdded;
                    if (added != null) added(contact);
                }
                return true;
            }
            finally
            {
                try { promptLock.Release(); } catch (ObjectDisposedException) { }
            }
        }

        private void HandleUpload(
            Stream stream, Stream body, Dictionary<string, string> qs,
            Dictionary<string, string> headers, bool isWeb)
        {
            string sid = DropUtil.Get(qs, "sessionId");
            string token = DropUtil.Get(qs, "token");
            string fileId = DropUtil.Get(qs, "fileId");

            UploadSession session;
            UploadFileEntry entry;
            lock (stateLock)
            {
                if (!sessions.TryGetValue(sid, out session) ||
                    session.IsWeb != isWeb ||
                    !session.Files.TryGetValue(fileId, out entry) ||
                    !DropUtil.FixedTimeEquals(entry.Token, token))
                {
                    WriteJson(stream, 403, "Forbidden", "{\"message\":\"invalid or used token\"}");
                    return;
                }
                // Consume token immediately so it is strictly single-use.
                session.Files.Remove(fileId);
                if (session.Files.Count == 0) sessions.Remove(sid);
            }

            long contentLength = 0;
            string clHeader = DropUtil.GetHeader(headers, "Content-Length");
            if (!string.IsNullOrEmpty(clHeader))
                long.TryParse(clHeader.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out contentLength);

            long maxAllowed = entry.ExpectedSize > 0
                ? Math.Min(MaxSingleFileBytes, entry.ExpectedSize + SizeAllowanceBytes)
                : MaxSingleFileBytes;
            if (contentLength > maxAllowed)
            {
                WriteJson(stream, 413, "Payload Too Large", "{\"message\":\"exceeds approved size\"}");
                if (contentLength <= 1024 * 1024) DrainQuietly(body, 1024 * 1024);
                return;
            }

            DropConfig cfg = GetConfigSnapshot();
            string saveDir = cfg.SaveDir;
            Directory.CreateDirectory(saveDir);

            if (!DropUtil.HasSufficientDiskSpace(saveDir, Math.Max(MinFreeDiskBytes, entry.ExpectedSize + 64L * 1024L * 1024L)))
            {
                WriteJson(stream, 507, "Insufficient Storage", "{\"message\":\"insufficient disk space\"}");
                return;
            }

            // Always use the sanitized filename approved during prepare, and reserve .part atomically.
            string safeName = entry.FileName;
            string targetPath;
            string tempPath;
            lock (stateLock)
                DropUtil.ReserveUniquePaths(saveDir, safeName, out targetPath, out tempPath);
            long progressTotal = entry.ExpectedSize > 0 ? entry.ExpectedSize : contentLength;

            long written = 0;
            string actualSha = "";
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize))
                {
                    byte[] buf = new byte[BufferSize];
                    int read;
                    Stopwatch sw = Stopwatch.StartNew();
                    while ((read = body.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (session.Cancelled) throw new OperationCanceledException();
                        if (written + read > maxAllowed)
                        {
                            TryDelete(tempPath);
                            WriteJson(stream, 413, "Payload Too Large", "{\"message\":\"exceeds approved size\"}");
                            return;
                        }
                        fs.Write(buf, 0, read);
                        sha.TransformBlock(buf, 0, read, null, 0);
                        written += read;
                        if (sw.ElapsedMilliseconds >= 120)
                        {
                            sw.Restart();
                            int pct = progressTotal > 0 ? (int)Math.Min(99, written * 100 / progressTotal) : -1;
                            ReportProgress(safeName, pct);
                        }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    actualSha = DropUtil.ToHex(sha.Hash).ToLowerInvariant();
                }

                if (!string.IsNullOrEmpty(entry.ExpectedSha) &&
                    !string.Equals(entry.ExpectedSha, actualSha, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(tempPath);
                    WriteJson(stream, 422, "Unprocessable Entity", "{\"message\":\"checksum mismatch\"}");
                    return;
                }

                File.Move(tempPath, targetPath);
                Native.WriteZoneIdentifier(targetPath);
                ReportProgress(safeName, 100);
                Log(Lang.F("dr_recv_ok", Path.GetFileName(targetPath), DropUtil.FormatBytes(written), session.SenderName));
                Action<string, long, string> fr = FileReceived;
                if (fr != null) fr(targetPath, written, session.SenderName);
                WriteJson(stream, 200, "OK", "{}");
            }
            catch (OperationCanceledException)
            {
                TryDelete(tempPath);
                Log(Lang.T("dr_cancelled"));
                WriteJson(stream, 409, "Conflict", "{\"message\":\"cancelled\"}");
            }
            catch (Exception ex)
            {
                TryDelete(tempPath);
                WriteJson(stream, 500, "Internal Server Error", "{\"message\":" + DropUtil.JsonStr(ex.Message) + "}");
            }
        }

        private void HandleWebDownload(Stream stream, string id)
        {
            DropSharedFile file = null;
            lock (stateLock)
            {
                foreach (DropSharedFile f in sharedFiles)
                    if (string.Equals(f.Id, id, StringComparison.Ordinal)) { file = f; break; }
            }
            if (file == null || !File.Exists(file.FilePath))
            {
                WriteJson(stream, 404, "Not Found", "{\"message\":\"file not found\"}");
                return;
            }
            StreamFileResponse(stream, file.FilePath, file.FileName);
        }

        private void HandleWebDownloadAllZip(Stream stream)
        {
            List<DropSharedFile> files = GetSharedFilesSnapshot();
            if (files.Count == 0)
            {
                WriteJson(stream, 404, "Not Found", "{\"message\":\"no shared files\"}");
                return;
            }
            string tempZip = Path.Combine(Path.GetTempPath(), "CompanianDrop-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                using (FileStream zfs = new FileStream(tempZip, FileMode.Create, FileAccess.Write, FileShare.None))
                using (ZipArchive zip = new ZipArchive(zfs, ZipArchiveMode.Create, false))
                {
                    HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (DropSharedFile f in files)
                    {
                        if (!File.Exists(f.FilePath)) continue;
                        string entryName = DropUtil.SanitizeFileName(f.FileName);
                        string candidate = entryName;
                        int idx = 1;
                        while (!used.Add(candidate))
                        {
                            candidate = Path.GetFileNameWithoutExtension(entryName) + " (" + idx + ")" + Path.GetExtension(entryName);
                            idx++;
                        }
                        ZipArchiveEntry entry = zip.CreateEntry(candidate, CompressionLevel.Fastest);
                        using (FileStream src = new FileStream(f.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize))
                        using (Stream dst = entry.Open())
                        {
                            src.CopyTo(dst, BufferSize);
                        }
                    }
                }
                StreamFileResponse(stream, tempZip, "Companian-Drop.zip");
            }
            finally
            {
                TryDelete(tempZip);
            }
        }

        private static void StreamFileResponse(Stream stream, string filePath, string downloadName)
        {
            FileInfo fi = new FileInfo(filePath);
            string encodedName = Uri.EscapeDataString(downloadName);
            string header =
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: application/octet-stream\r\n" +
                "Content-Length: " + fi.Length.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                "Content-Disposition: attachment; filename=\"" + DropUtil.AsciiFileName(downloadName) + "\"; filename*=UTF-8''" + encodedName + "\r\n" +
                "X-Content-Type-Options: nosniff\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(header);
            stream.Write(hb, 0, hb.Length);

            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize))
            {
                byte[] buf = new byte[BufferSize];
                int read;
                while ((read = fs.Read(buf, 0, buf.Length)) > 0)
                    stream.Write(buf, 0, read);
            }
            stream.Flush();
        }

        // ------------------------------------------------------------------ Outgoing LocalSend v2 Sender

        public void SendFiles(DropPeer peer, IList<string> filePaths, string pin, Action<string, int> onProgress)
        {
            if (peer == null) throw new ArgumentNullException("peer");
            if (filePaths == null || filePaths.Count == 0) return;
            cancelOutgoing = false;

            try
            {
                SendFilesWithProtocol(peer, peer.Protocol, filePaths, pin, onProgress);
            }
            catch (WebException)
            {
                if (!peer.AllowHttpFallback || !string.Equals(peer.Protocol, "https", StringComparison.OrdinalIgnoreCase))
                    throw;
                SendFilesWithProtocol(peer, "http", filePaths, pin, onProgress);
            }
        }

        public void SendText(DropPeer peer, string text, string pin)
        {
            if (peer == null) throw new ArgumentNullException("peer");
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                SendTextWithProtocol(peer, peer.Protocol, text, pin);
            }
            catch (WebException)
            {
                if (!peer.AllowHttpFallback || !string.Equals(peer.Protocol, "https", StringComparison.OrdinalIgnoreCase))
                    throw;
                SendTextWithProtocol(peer, "http", text, pin);
            }
        }

        private void SendTextWithProtocol(DropPeer peer, string proto, string text, string pin)
        {
            DropConfig cfg = GetConfigSnapshot();
            string url = proto + "://" + peer.Ip + ":" + peer.Port + "/api/localsend/v2/prepare-upload" +
                         (string.IsNullOrEmpty(pin) ? "" : "?pin=" + Uri.EscapeDataString(pin));
            byte[] textBytes = Encoding.UTF8.GetBytes(text);
            string bodyJson = "{\"info\":" + BuildDeviceInfoJson(cfg, false) +
                              ",\"files\":{\"t1\":{\"id\":\"t1\",\"fileName\":\"message.txt\",\"size\":" +
                              textBytes.Length.ToString(CultureInfo.InvariantCulture) +
                              ",\"fileType\":\"text/plain\",\"preview\":" + DropUtil.JsonStr(text) + "}}}";
            HttpWebRequest req = CreateWebRequest(url, "POST", 45000, peer.Fingerprint);
            req.ContentType = "application/json; charset=utf-8";
            byte[] bodyBytes = Encoding.UTF8.GetBytes(bodyJson);
            req.ContentLength = bodyBytes.Length;
            using (Stream rs = req.GetRequestStream()) rs.Write(bodyBytes, 0, bodyBytes.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
            Log(Lang.F("dr_sent_ok", 1, peer.Alias));
        }

        private void SendFilesWithProtocol(DropPeer peer, string protocol, IList<string> filePaths, string pin, Action<string, int> onProgress)
        {
            DropConfig cfg = GetConfigSnapshot();
            string baseUrl = protocol + "://" + peer.Ip + ":" + peer.Port;
            string prepareUrl = baseUrl + "/api/localsend/v2/prepare-upload" +
                                (string.IsNullOrEmpty(pin) ? "" : "?pin=" + Uri.EscapeDataString(pin));

            List<string> ids = new List<string>();
            List<string> names = new List<string>();
            List<long> sizes = new List<long>();

            StringBuilder filesJson = new StringBuilder("{");
            for (int i = 0; i < filePaths.Count; i++)
            {
                string path = filePaths[i];
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) continue;
                string id = "f" + (i + 1).ToString(CultureInfo.InvariantCulture);
                string hash = DropUtil.ComputeFileSha256(path);
                ids.Add(id);
                names.Add(fi.Name);
                sizes.Add(fi.Length);

                if (ids.Count > 1) filesJson.Append(',');
                filesJson.Append(DropUtil.JsonStr(id)).Append(":{")
                         .Append("\"id\":").Append(DropUtil.JsonStr(id))
                         .Append(",\"fileName\":").Append(DropUtil.JsonStr(fi.Name))
                         .Append(",\"size\":").Append(fi.Length.ToString(CultureInfo.InvariantCulture))
                         .Append(",\"fileType\":\"application/octet-stream\"")
                         .Append(",\"sha256\":").Append(DropUtil.JsonStr(hash))
                         .Append('}');
            }
            filesJson.Append('}');
            if (ids.Count == 0) return;

            string bodyJson = "{\"info\":" + BuildDeviceInfoJson(cfg, false) + ",\"files\":" + filesJson.ToString() + "}";
            string respText;
            HttpWebRequest prep = CreateWebRequest(prepareUrl, "POST", 60000, peer.Fingerprint);
            prep.ContentType = "application/json; charset=utf-8";
            byte[] bodyBytes = Encoding.UTF8.GetBytes(bodyJson);
            prep.ContentLength = bodyBytes.Length;
            using (Stream rs = prep.GetRequestStream()) rs.Write(bodyBytes, 0, bodyBytes.Length);
            using (HttpWebResponse resp = (HttpWebResponse)prep.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                respText = sr.ReadToEnd();

            IDictionary<string, object> parsed = new JavaScriptSerializer().DeserializeObject(respText) as IDictionary<string, object>;
            if (parsed == null) throw new InvalidOperationException("Invalid response from receiver.");
            string sessionId = DropUtil.Str(parsed, "sessionId");
            IDictionary<string, object> tokens = DropUtil.Obj(parsed, "files");
            if (string.IsNullOrEmpty(sessionId) || tokens == null)
                throw new InvalidOperationException("Receiver did not return upload tokens.");

            long totalAll = 0;
            for (int i = 0; i < sizes.Count; i++) totalAll += sizes[i];
            long sentAll = 0;

            for (int i = 0; i < ids.Count; i++)
            {
                if (cancelOutgoing) throw new OperationCanceledException();
                string token = DropUtil.Str(tokens, ids[i]);
                if (string.IsNullOrEmpty(token)) continue;

                string uploadUrl = baseUrl + "/api/localsend/v2/upload?sessionId=" + Uri.EscapeDataString(sessionId) +
                                   "&fileId=" + Uri.EscapeDataString(ids[i]) +
                                   "&token=" + Uri.EscapeDataString(token);
                HttpWebRequest up = CreateWebRequest(uploadUrl, "POST", 30 * 60 * 1000, peer.Fingerprint);
                up.ContentType = "application/octet-stream";
                up.AllowWriteStreamBuffering = false;
                up.ContentLength = sizes[i];

                using (FileStream fs = new FileStream(filePaths[i], FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize))
                using (Stream outStream = up.GetRequestStream())
                {
                    byte[] buf = new byte[BufferSize];
                    int read;
                    Stopwatch sw = Stopwatch.StartNew();
                    while ((read = fs.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (cancelOutgoing) throw new OperationCanceledException();
                        outStream.Write(buf, 0, read);
                        sentAll += read;
                        if (sw.ElapsedMilliseconds >= 100)
                        {
                            sw.Restart();
                            int pct = totalAll > 0 ? (int)Math.Min(100, sentAll * 100 / totalAll) : 100;
                            if (onProgress != null) onProgress(names[i], pct);
                        }
                    }
                }
                using (HttpWebResponse resp = (HttpWebResponse)up.GetResponse()) { }
            }

            if (onProgress != null) onProgress(names[names.Count - 1], 100);
            Log(Lang.F("dr_sent_ok", ids.Count, peer.Alias));
        }

        // ------------------------------------------------------------------ Helpers

        private static bool IsTrustedFingerprint(DropConfig cfg, string fp)
        {
            if (cfg.Contacts == null || string.IsNullOrEmpty(fp)) return false;
            foreach (DropContact c in cfg.Contacts)
            {
                if (!string.IsNullOrEmpty(c.Fingerprint) &&
                    string.Equals(c.Fingerprint, fp, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool IsTrustedWebName(DropConfig cfg, string name)
        {
            if (cfg.Contacts == null || string.IsNullOrWhiteSpace(name)) return false;
            string trimmed = name.Trim();
            foreach (DropContact c in cfg.Contacts)
            {
                if (!string.IsNullOrEmpty(c.Name) &&
                    string.Equals(c.Name.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void PruneSessionsLocked()
        {
            DateTime cutoff = DateTime.UtcNow.AddMinutes(-15);
            List<string> stale = new List<string>();
            foreach (KeyValuePair<string, UploadSession> kv in sessions)
                if (kv.Value.CreatedUtc < cutoff) stale.Add(kv.Key);
            foreach (string key in stale) sessions.Remove(key);

            DateTime now = DateTime.UtcNow;
            List<string> staleAuth = new List<string>();
            foreach (KeyValuePair<string, WebAuthState> kv in webAuths)
                if (kv.Value.ExpiresUtc < now) staleAuth.Add(kv.Key);
            foreach (string key in staleAuth) webAuths.Remove(key);
        }

        private string BuildDeviceInfoJson(DropConfig cfg, bool announcement)
        {
            return "{" +
                "\"alias\":" + DropUtil.JsonStr(cfg.DeviceName) + "," +
                "\"version\":\"2.0\"," +
                "\"deviceModel\":\"Windows · Companian\"," +
                "\"deviceType\":\"desktop\"," +
                "\"fingerprint\":" + DropUtil.JsonStr(fingerprint) + "," +
                "\"port\":" + activePort.ToString(CultureInfo.InvariantCulture) + "," +
                "\"protocol\":\"https\"," +
                "\"download\":true" +
                (announcement ? ",\"announcement\":true" : "") +
                "}";
        }

        private static HttpWebRequest CreateWebRequest(string url, string method, int timeoutMs, string expectedFingerprint)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.KeepAlive = false;
            if (!string.IsNullOrEmpty(expectedFingerprint))
            {
                string pinned = expectedFingerprint;
                req.ServerCertificateValidationCallback = delegate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors errors)
                {
                    if (certificate == null) return false;
                    using (SHA256 sha = SHA256.Create())
                    {
                        string actual = DropUtil.ToHex(sha.ComputeHash(certificate.GetRawCertData()));
                        return DropUtil.FixedTimeEquals(actual.ToLowerInvariant(), pinned.ToLowerInvariant());
                    }
                };
            }
            else
            {
                req.ServerCertificateValidationCallback = delegate { return true; };
            }
            return req;
        }

        private static Stream CreateBodyStream(Stream raw, Dictionary<string, string> headers)
        {
            string te;
            if (headers.TryGetValue("Transfer-Encoding", out te) &&
                te.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
                return new ChunkedReadStream(raw);

            string cl;
            long len = 0;
            if (headers.TryGetValue("Content-Length", out cl))
                long.TryParse(cl.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out len);
            return new BoundedReadStream(raw, Math.Max(0, len));
        }

        private static void WriteJson(Stream stream, int code, string reason, string json)
        {
            WriteResponse(stream, code, reason, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), "");
        }

        private static void WriteResponse(Stream stream, int code, string reason, string contentType, byte[] body, string extraHeaders)
        {
            string hdr = "HTTP/1.1 " + code.ToString(CultureInfo.InvariantCulture) + " " + reason + "\r\n" +
                         "Content-Type: " + contentType + "\r\n" +
                         "Content-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                         "Cache-Control: no-store\r\n" +
                         "X-Content-Type-Options: nosniff\r\n" +
                         (extraHeaders ?? "") +
                         "Connection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(hdr);
            stream.Write(hb, 0, hb.Length);
            if (body.Length > 0) stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private void NotifyTextReceived(string text, string senderName)
        {
            string preview = text.Length > 80 ? text.Substring(0, 80) + "…" : text;
            Log(Lang.F("dr_text_received", senderName, preview.Replace("\r", " ").Replace("\n", " ")));
            Action<string, string> h = TextReceived;
            if (h != null) h(text, senderName);
        }

        private void ReportProgress(string name, int percent)
        {
            Action<string, int> h = TransferProgress;
            if (h != null) h(name, percent);
        }

        private void Log(string text)
        {
            Action<string> h = LogMessage;
            if (h != null) h(text);
        }

        private static void DrainQuietly(Stream body, int maxBytes)
        {
            try
            {
                byte[] buf = new byte[8192];
                int total = 0, n;
                while (total < maxBytes && (n = body.Read(buf, 0, Math.Min(buf.Length, maxBytes - total))) > 0)
                    total += n;
            }
            catch (Exception) { }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static string BuildWebAppHtml(DropConfig cfg)
        {
            string safeName = WebUtility.HtmlEncode(cfg.DeviceName);
            string pinDisplay = string.IsNullOrEmpty(cfg.Pin) ? "none" : "block";
            string lblSend = WebUtility.HtmlEncode(Lang.T("dr_web_send_files"));
            string lblPick = WebUtility.HtmlEncode(Lang.T("dr_web_pick_btn"));
            string lblDl = WebUtility.HtmlEncode(Lang.T("dr_web_download"));
            string lblZip = WebUtility.HtmlEncode(Lang.T("dr_web_download_zip"));
            string lblText = WebUtility.HtmlEncode(Lang.T("dr_web_text_title"));
            string lblSendText = WebUtility.HtmlEncode(Lang.T("dr_web_send_text"));
            string lblCopy = WebUtility.HtmlEncode(Lang.T("dr_web_copy"));
            string lblUnlock = WebUtility.HtmlEncode(Lang.T("dr_web_unlock"));

            return "<!DOCTYPE html><html lang='" + WebUtility.HtmlEncode(Lang.Code) + "'><head><meta charset='utf-8'>" +
                "<meta name='viewport' content='width=device-width,initial-scale=1'>" +
                "<title>Companian Drop · " + safeName + "</title>" +
                "<style>" +
                "*{box-sizing:border-box;margin:0;padding:0}" +
                "body{font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;background:#0f131c;color:#f1f5f9;padding:16px;max-width:520px;margin:0 auto}" +
                ".brand{display:flex;align-items:center;justify-content:space-between;margin-bottom:14px}" +
                ".title{font-size:20px;font-weight:700}.sub{font-size:12px;color:#94a3b8;margin-top:2px}" +
                ".pill{font-size:11px;font-weight:600;padding:4px 10px;border-radius:999px;background:#10b98126;color:#34d399;border:1px solid #10b98155}" +
                ".card{background:#171d2b;border:1px solid #273147;border-radius:14px;padding:15px;margin-bottom:13px}" +
                "h2{font-size:13.5px;font-weight:600;color:#cbd5e1;margin-bottom:10px}" +
                "input[type=text],input[type=password],textarea{width:100%;padding:10px 12px;border-radius:10px;border:1px solid #334155;background:#0f1523;color:#f8fafc;font-size:14px;margin-bottom:8px;font-family:inherit}" +
                "textarea{min-height:74px;resize:vertical}" +
                ".btn{display:block;width:100%;padding:12px;border-radius:11px;border:0;background:#6366f1;color:#fff;font-size:14px;font-weight:600;text-align:center;cursor:pointer;text-decoration:none}" +
                ".btn:active{opacity:.85}.btn.sec{background:#273147;margin-top:8px;font-size:13px;padding:10px}" +
                ".bar{height:6px;background:#0f1523;border-radius:999px;overflow:hidden;margin-top:10px;display:none}" +
                ".bar>div{height:100%;width:0;background:#6366f1;transition:width .1s}" +
                ".status{font-size:12.5px;color:#94a3b8;margin-top:8px;min-height:17px}" +
                ".item{display:flex;align-items:center;justify-content:space-between;padding:9px 0;border-bottom:1px solid #242f45;gap:10px}" +
                ".item:last-child{border-bottom:0}.fname{font-size:13px;word-break:break-all}.fsize{font-size:11px;color:#94a3b8}" +
                ".dl{padding:6px 12px;border-radius:8px;background:#26324d;color:#e2e8f0;text-decoration:none;font-size:12px;font-weight:600;white-space:nowrap}" +
                "</style></head><body>" +
                "<div class='brand'><div><div class='title'>" + safeName + "</div>" +
                "<div class='sub'>Companian Drop · 100% Local</div></div>" +
                "<span class='pill'>● Direct</span></div>" +
                "<div class='card'>" +
                "<input id='sender' type='text' placeholder='Device / Name'>" +
                "<input id='pin' type='password' placeholder='PIN' style='display:" + pinDisplay + "'>" +
                "<button class='btn sec' onclick='unlock()'>" + lblUnlock + "</button>" +
                "<div class='status' id='authst'></div></div>" +
                "<div class='card'><h2>" + lblSend + "</h2>" +
                "<input id='picker' type='file' multiple style='display:none'>" +
                "<button class='btn' onclick=\"document.getElementById('picker').click()\">" + lblPick + "</button>" +
                "<div class='bar' id='bar'><div id='fill'></div></div>" +
                "<div class='status' id='st'></div></div>" +
                "<div class='card'><h2>" + lblDl + "</h2>" +
                "<div id='flist'><div class='fsize'>-</div></div>" +
                "<a class='btn sec' href='/web/download-all.zip' id='zipbtn' style='display:none'>" + lblZip + "</a></div>" +
                "<div class='card'><h2>" + lblText + "</h2>" +
                "<div id='sharedtxt' class='fsize' style='white-space:pre-wrap;margin-bottom:8px'></div>" +
                "<button class='btn sec' id='copybtn' style='display:none;margin-bottom:8px' onclick='copyShared()'>" + lblCopy + "</button>" +
                "<textarea id='msgbox' placeholder='Text / URL...'></textarea>" +
                "<button class='btn sec' onclick='sendText()'>" + lblSendText + "</button>" +
                "<div class='status' id='txtst'></div></div>" +
                "<script>" +
                "var dropKey=(new URLSearchParams(location.search)).get('k')||'';" +
                "function kh(o){o=o||{};if(dropKey)o['X-Drop-Key']=dropKey;return o}" +
                "function kq(u){return dropKey?(u+(u.indexOf('?')>=0?'&':'?')+'k='+encodeURIComponent(dropKey)):u}" +
                "function fmt(b){if(b<1024)return b+' B';if(b<1048576)return (b/1024).toFixed(1)+' KB';return (b/1048576).toFixed(1)+' MB'}" +
                "function setSt(id,t,c){var e=document.getElementById(id);e.textContent=t;e.style.color=c||'#94a3b8'}" +
                "function nm(){return document.getElementById('sender').value.trim()||'Phone'}" +
                "async function unlock(){try{var r=await fetch('/web/auth',{method:'POST',headers:kh({'Content-Type':'application/json'}),body:JSON.stringify({senderName:nm(),pin:document.getElementById('pin').value.trim()})});" +
                "if(!r.ok){setSt('authst','Error ('+r.status+')','#fb7185');return;}setSt('authst','OK','#34d399');await loadFiles();await loadText();}catch(e){setSt('authst','Network error','#fb7185');}}" +
                "async function loadFiles(){try{var r=await fetch('/web/files?name='+encodeURIComponent(nm()),{headers:kh()});var box=document.getElementById('flist');var z=document.getElementById('zipbtn');" +
                "if(!r.ok){box.innerHTML='<div class=\"fsize\">Locked ('+r.status+')</div>';z.style.display='none';return;}" +
                "var arr=await r.json();if(!arr.length){box.innerHTML='<div class=\"fsize\">—</div>';z.style.display='none';return;}" +
                "z.href=kq('/web/download-all.zip');z.style.display='block';box.innerHTML='';arr.forEach(function(f){var d=document.createElement('div');d.className='item';" +
                "var l=document.createElement('div');var fn=document.createElement('div');fn.className='fname';fn.textContent=f.name;" +
                "var fs=document.createElement('div');fs.className='fsize';fs.textContent=fmt(f.size);l.appendChild(fn);l.appendChild(fs);" +
                "var a=document.createElement('a');a.className='dl';a.textContent='↓';a.href=kq('/web/download/'+encodeURIComponent(f.id));" +
                "d.appendChild(l);d.appendChild(a);box.appendChild(d);});}catch(e){}}" +
                "async function loadText(){try{var r=await fetch('/web/text?name='+encodeURIComponent(nm()),{headers:kh()});if(!r.ok)return;var d=await r.json();" +
                "var el=document.getElementById('sharedtxt');var cb=document.getElementById('copybtn');el.textContent=d.text||'';cb.style.display=d.text?'block':'none';}catch(e){}}" +
                "function copyShared(){var t=document.getElementById('sharedtxt').textContent;if(!t)return;" +
                "var done=function(){setSt('txtst','Copied!','#34d399');setTimeout(function(){setSt('txtst','')},1500);};" +
                "var fallback=function(){try{var ta=document.createElement('textarea');ta.value=t;ta.style.position='fixed';ta.style.left='-9999px';document.body.appendChild(ta);ta.focus();ta.select();ta.setSelectionRange(0,t.length);var ok=document.execCommand('copy');document.body.removeChild(ta);if(ok)done();else setSt('txtst','Copy failed','#fb7185');}catch(e){setSt('txtst','Copy failed','#fb7185');}};" +
                "if(navigator.clipboard&&window.isSecureContext){navigator.clipboard.writeText(t).then(done,fallback);}else{fallback();}}" +
                "async function sendText(){var t=document.getElementById('msgbox').value;if(!t.trim())return;try{var r=await fetch('/web/text',{method:'POST',headers:kh({'Content-Type':'application/json'}),body:JSON.stringify({senderName:nm(),pin:document.getElementById('pin').value.trim(),text:t})});" +
                "if(!r.ok){setSt('txtst','Error ('+r.status+')','#fb7185');return;}document.getElementById('msgbox').value='';setSt('txtst','Sent!','#34d399');}catch(e){setSt('txtst','Network error','#fb7185');}}" +
                "document.getElementById('picker').addEventListener('change',async function(ev){" +
                "var files=Array.from(ev.target.files);if(!files.length)return;var bar=document.getElementById('bar');var fill=document.getElementById('fill');" +
                "try{setSt('st','...','#fbbf24');" +
                "var pr=await fetch('/web/prepare',{method:'POST',headers:kh({'Content-Type':'application/json'}),body:JSON.stringify({senderName:nm(),pin:document.getElementById('pin').value.trim(),files:files.map(function(f){return {name:f.name,size:f.size}})})});" +
                "if(!pr.ok){setSt('st','Rejected ('+pr.status+')','#fb7185');return;}" +
                "var sess=await pr.json();bar.style.display='block';" +
                "for(var i=0;i<files.length;i++){var f=files[i];var fid='f'+(i+1);var tok=sess.files[fid];fill.style.width='0%';" +
                "setSt('st',(i+1)+'/'+files.length+': '+f.name,'#a5b4fc');" +
                "await new Promise(function(res,rej){var x=new XMLHttpRequest();" +
                "x.open('POST','/web/upload?sessionId='+encodeURIComponent(sess.sessionId)+'&fileId='+encodeURIComponent(fid)+'&token='+encodeURIComponent(tok));" +
                "if(dropKey)x.setRequestHeader('X-Drop-Key',dropKey);" +
                "x.upload.onprogress=function(e){if(e.lengthComputable)fill.style.width=Math.round(e.loaded*100/e.total)+'%'};" +
                "x.onload=function(){if(x.status>=200&&x.status<300)res();else rej(x.status)};x.onerror=function(){rej('network')};x.send(f);});}" +
                "fill.style.width='100%';setSt('st','OK ('+files.length+')','#34d399');}" +
                "catch(e){setSt('st','Error: '+e,'#fb7185');}finally{ev.target.value='';}});" +
                "loadFiles();loadText();</script></body></html>";
        }
    }

    internal static class DropUtil
    {
        private static readonly HashSet<string> ReservedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        public static string DefaultDownloadDir()
        {
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string dl = Path.Combine(user, "Downloads");
            return Path.Combine(Directory.Exists(dl) ? dl : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Companian Drop");
        }

        public static string SanitizeFileName(string name)
        {
            string clean = string.IsNullOrEmpty(name) ? "file" : name;
            clean = clean.Replace('\\', '/');
            int slash = clean.LastIndexOf('/');
            if (slash >= 0) clean = clean.Substring(slash + 1);
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(clean.Length);
            foreach (char ch in clean)
                sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);
            string res = sb.ToString().Trim().Trim('.');
            if (res.Length == 0) return "file";

            string stem = Path.GetFileNameWithoutExtension(res);
            if (ReservedNames.Contains(stem))
                res = "_" + res;

            if (res.Length > 180)
            {
                string ext = Path.GetExtension(res);
                res = res.Substring(0, Math.Max(1, 180 - ext.Length)) + ext;
            }
            return res;
        }

        public static string AsciiFileName(string name)
        {
            StringBuilder sb = new StringBuilder(name.Length);
            foreach (char ch in name)
                sb.Append(ch >= 32 && ch <= 126 && ch != '"' && ch != '\\' ? ch : '_');
            return sb.ToString();
        }

        public static void ReserveUniquePaths(string dir, string fileName, out string targetPath, out string tempPath)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);
            for (int i = 0; i < 10000; i++)
            {
                string candidate = i == 0
                    ? Path.Combine(dir, fileName)
                    : Path.Combine(dir, stem + " (" + i.ToString(CultureInfo.InvariantCulture) + ")" + ext);
                string part = candidate + ".part";
                if (File.Exists(candidate) || File.Exists(part)) continue;
                try
                {
                    using (new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                    targetPath = candidate;
                    tempPath = part;
                    return;
                }
                catch (IOException) { }
            }
            string fallback = Path.Combine(dir, Guid.NewGuid().ToString("N") + ext);
            string fallbackPart = fallback + ".part";
            using (new FileStream(fallbackPart, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            targetPath = fallback;
            tempPath = fallbackPart;
        }

        public static void CleanupStalePartFiles(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                DateTime cutoff = DateTime.UtcNow.AddHours(-24);
                foreach (string path in Directory.GetFiles(dir, "*.part"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(path) < cutoff)
                            File.Delete(path);
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        public static string UniquePath(string dir, string fileName)
        {
            string path = Path.Combine(dir, fileName);
            if (!File.Exists(path) && !File.Exists(path + ".part")) return path;
            string stem = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);
            for (int i = 1; i < 10000; i++)
            {
                string candidate = Path.Combine(dir, stem + " (" + i.ToString(CultureInfo.InvariantCulture) + ")" + ext);
                if (!File.Exists(candidate) && !File.Exists(candidate + ".part")) return candidate;
            }
            return Path.Combine(dir, Guid.NewGuid().ToString("N") + ext);
        }

        public static bool HasSufficientDiskSpace(string dir, long requiredBytes)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(dir));
                if (string.IsNullOrEmpty(root)) return true;
                DriveInfo drive = new DriveInfo(root);
                return drive.AvailableFreeSpace >= requiredBytes;
            }
            catch (Exception) { return true; }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            if (bytes < 1024L * 1024L) return (bytes / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " KB";
            if (bytes < 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.##", CultureInfo.CurrentCulture) + " MB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.##", CultureInfo.CurrentCulture) + " GB";
        }

        public static string ComputeFileSha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                return ToHex(sha.ComputeHash(fs)).ToLowerInvariant();
        }

        public static string RandomHex(int byteCount)
        {
            byte[] buf = new byte[byteCount];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
                rng.GetBytes(buf);
            return ToHex(buf);
        }

        public static bool FixedTimeEquals(string a, string b)
        {
            byte[] ba = Encoding.UTF8.GetBytes(a ?? "");
            byte[] bb = Encoding.UTF8.GetBytes(b ?? "");
            if (ba.Length != bb.Length) return false;
            int diff = 0;
            for (int i = 0; i < ba.Length; i++) diff |= ba[i] ^ bb[i];
            return diff == 0;
        }

        public static bool IsValidPeerEndpoint(string protocol, int port)
        {
            bool protoOk = string.Equals(protocol, "http", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(protocol, "https", StringComparison.OrdinalIgnoreCase);
            return protoOk && port >= 1024 && port <= 65535;
        }

        public static bool IsPrivateIpv4(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return false;
            if (ip.StartsWith("192.168.", StringComparison.Ordinal) || ip.StartsWith("10.", StringComparison.Ordinal))
                return true;
            if (!ip.StartsWith("172.", StringComparison.Ordinal)) return false;
            string[] p = ip.Split('.');
            int second;
            return p.Length == 4 && int.TryParse(p[1], out second) && second >= 16 && second <= 31;
        }

        public static bool IsLanIpv4(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return false;
            return IsPrivateIpv4(ip) || ip.StartsWith("127.", StringComparison.Ordinal) || ip.StartsWith("169.254.", StringComparison.Ordinal);
        }

        public static string ToHex(byte[] bytes)
        {
            char[] hex = new char[bytes.Length * 2];
            const string digits = "0123456789abcdef";
            for (int i = 0; i < bytes.Length; i++)
            {
                hex[i * 2] = digits[bytes[i] >> 4];
                hex[i * 2 + 1] = digits[bytes[i] & 0x0F];
            }
            return new string(hex);
        }

        public static string ReadAsciiLine(Stream s, int maxLen)
        {
            StringBuilder sb = new StringBuilder();
            while (sb.Length < maxLen)
            {
                int b = s.ReadByte();
                if (b < 0 || b == '\n') break;
                if (b != '\r') sb.Append((char)b);
            }
            return sb.ToString();
        }

        public static string ReadUtf8Bounded(Stream s, int maxBytes)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[4096];
                int read;
                while (ms.Length < maxBytes && (read = s.Read(buf, 0, Math.Min(buf.Length, maxBytes - (int)ms.Length))) > 0)
                    ms.Write(buf, 0, read);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static Dictionary<string, string> ParseQuery(string query)
        {
            Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(query)) return dict;
            foreach (string pair in query.Split('&'))
            {
                if (pair.Length == 0) continue;
                int eq = pair.IndexOf('=');
                if (eq < 0) dict[Uri.UnescapeDataString(pair.Replace('+', ' '))] = "";
                else
                {
                    dict[Uri.UnescapeDataString(pair.Substring(0, eq).Replace('+', ' '))] =
                        Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                }
            }
            return dict;
        }

        public static Dictionary<string, string> ParseCookies(string cookieHeader)
        {
            Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(cookieHeader)) return dict;
            foreach (string part in cookieHeader.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                dict[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Trim();
            }
            return dict;
        }

        public static string GetHeader(Dictionary<string, string> d, string key)
        {
            string v;
            return d != null && d.TryGetValue(key, out v) ? v : "";
        }

        public static string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d != null && d.TryGetValue(key, out v) ? v : "";
        }

        public static string Str(IDictionary<string, object> d, string key)
        {
            object o;
            return d != null && d.TryGetValue(key, out o) ? o as string : null;
        }

        public static IDictionary<string, object> Obj(IDictionary<string, object> d, string key)
        {
            object o;
            return d != null && d.TryGetValue(key, out o) ? o as IDictionary<string, object> : null;
        }

        public static int IntVal(IDictionary<string, object> d, string key, int def)
        {
            object o;
            if (d == null || !d.TryGetValue(key, out o) || o == null) return def;
            try { return Convert.ToInt32(o, CultureInfo.InvariantCulture); }
            catch { return def; }
        }

        public static long LongVal(IDictionary<string, object> d, string key, long def)
        {
            object o;
            if (d == null || !d.TryGetValue(key, out o) || o == null) return def;
            try { return Convert.ToInt64(o, CultureInfo.InvariantCulture); }
            catch { return def; }
        }

        public static bool BoolVal(IDictionary<string, object> d, string key, bool def)
        {
            object o;
            if (d == null || !d.TryGetValue(key, out o) || !(o is bool)) return def;
            return (bool)o;
        }

        public static string JsonStr(string s)
        {
            StringBuilder sb = new StringBuilder("\"");
            foreach (char ch in s ?? "")
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)ch);
                        else sb.Append(ch);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }

    internal sealed class PeekStream : Stream
    {
        private readonly Stream inner;
        private int peekByte;

        public PeekStream(Stream inner, byte first) { this.inner = inner; peekByte = first; }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return inner.CanWrite; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { inner.Flush(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { inner.Write(buffer, offset, count); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count <= 0) return 0;
            if (peekByte >= 0) { buffer[offset] = (byte)peekByte; peekByte = -1; return 1; }
            return inner.Read(buffer, offset, count);
        }

        public override int ReadByte()
        {
            if (peekByte >= 0) { int b = peekByte; peekByte = -1; return b; }
            return inner.ReadByte();
        }
    }

    internal sealed class BoundedReadStream : Stream
    {
        private readonly Stream inner;
        private long remaining;

        public BoundedReadStream(Stream inner, long length) { this.inner = inner; remaining = length; }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (remaining <= 0) return 0;
            int n = inner.Read(buffer, offset, (int)Math.Min(count, remaining));
            if (n > 0) remaining -= n;
            return n;
        }
    }

    internal sealed class ChunkedReadStream : Stream
    {
        private readonly Stream inner;
        private int chunkLeft;
        private bool done;

        public ChunkedReadStream(Stream inner) { this.inner = inner; }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (done) return 0;
            if (chunkLeft == 0)
            {
                string line = DropUtil.ReadAsciiLine(inner, 1024).Trim();
                int semi = line.IndexOf(';');
                if (semi >= 0) line = line.Substring(0, semi).Trim();
                int size;
                if (!int.TryParse(line, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size) || size <= 0)
                {
                    done = true;
                    return 0;
                }
                chunkLeft = size;
            }
            int n = inner.Read(buffer, offset, Math.Min(count, chunkLeft));
            if (n <= 0) { done = true; return 0; }
            chunkLeft -= n;
            if (chunkLeft == 0) DropUtil.ReadAsciiLine(inner, 16);
            return n;
        }
    }
}
