using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml;
using Companian;

internal static class CompanianTests
{
    private static int passed;

    private static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception("FAIL: " + msg);
        passed++;
    }

    [STAThread]
    private static int Main()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        ServicePointManager.ServerCertificateValidationCallback = delegate { return true; };

        TestLangAllKeysAllLocales();
        TestNativeStructAndMotw();
        TestSettingsDpapi();
        TestQrCodeVersions1To9();
        TestSequenceAndSetupJson();
        TestElevatedShortcutSecurity();
        TestDropUtilSecurity();
        TestDropEndToEndSecurityAndFeatures();
        TestMainFormAllPagesLoadCleanly();

        Console.WriteLine("ALL TESTS PASSED: " + passed + " assertions.");
        return 0;
    }

    private static void TestLangAllKeysAllLocales()
    {
        FieldInfo mapField = typeof(Lang).GetField("map", BindingFlags.NonPublic | BindingFlags.Static);
        Dictionary<string, string[]> map = (Dictionary<string, string[]>)mapField.GetValue(null);
        Assert(map.Count > 190, "Lang map should have >190 keys, got " + map.Count);

        foreach (string code in Lang.Codes)
        {
            Lang.Set(code);
            foreach (string key in map.Keys)
            {
                string val = Lang.T(key);
                Assert(!string.IsNullOrEmpty(val) && val != key, "Missing translation: " + code + ":" + key);
            }
        }
        Lang.Set("tr");
    }

    private static void TestNativeStructAndMotw()
    {
        int expectedSize = IntPtr.Size == 8 ? 40 : 28;
        int actualSize = Marshal.SizeOf(typeof(Native.INPUT));
        Assert(actualSize == expectedSize, "Native.INPUT size expected " + expectedSize + ", got " + actualSize);

        string tmp = Path.Combine(Path.GetTempPath(), "companian-motw-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(tmp, "test");
            bool written = Native.WriteZoneIdentifier(tmp);
            Assert(written, "WriteZoneIdentifier returned true on temp NTFS path");
            Assert(File.Exists(tmp), "File intact after MOTW");
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    private static void TestSettingsDpapi()
    {
        Settings s = new Settings();
        s.SetSecret("dr_pin", "9482");
        string raw = s.GetRaw("dr_pin");
        Assert(raw != null && raw.StartsWith("dpapi:", StringComparison.Ordinal), "PIN stored with dpapi: prefix");
        Assert(!raw.Contains("9482"), "PIN raw value does not contain plaintext");
        Assert(s.GetSecret("dr_pin", "") == "9482", "PIN decrypts back accurately");

        s.Set("legacy_pin", "1234");
        Assert(s.GetSecret("legacy_pin", "") == "1234", "Legacy plaintext secret still readable");
    }

    private static void TestQrCodeVersions1To9()
    {
        Assert(QrCode.ComputeVersionBits(7) == 0x07C94, "QR V7 BCH version info");
        Assert(QrCode.ComputeVersionBits(8) == 0x085BC, "QR V8 BCH version info");
        Assert(QrCode.ComputeVersionBits(9) == 0x09A99, "QR V9 BCH version info");

        string wifi = QrCode.BuildWifiPayload("My;Net:1", "p\\a,s");
        Assert(wifi == @"WIFI:T:WPA;S:My\;Net\:1;P:p\\a\,s;;", "Wi-Fi QR escape");

        string[] samples =
        {
            "http://192.168.137.1:53317/?k=0123456789abcdef0123456789abcdef",
            QrCode.BuildWifiPayload("DESKTOP-OFFICE-5G", "VeryLongComplexPassphrase!123456"),
            new string('A', 220)
        };
        foreach (string s in samples)
        {
            bool[,] m = QrCode.Encode(s);
            int n = m.GetLength(0);
            Assert(n >= 21 && n <= 53 && (n - 17) % 4 == 0, "Valid QR size for len=" + s.Length + ": " + n);
            Assert(m[3, 3] && m[0, 0] && !m[1, 1], "Top-left finder");
            Assert(m[3, n - 4] && m[0, n - 1] && !m[1, n - 2], "Top-right finder");
            Assert(m[n - 4, 3] && m[n - 1, 0] && !m[n - 2, 1], "Bottom-left finder");
            Assert(m[n - 8, 8], "Dark module");
        }
        using (Bitmap bmp = QrCode.Render(samples[0], 176, Color.Black, Color.White))
            Assert(bmp.Width == 176 && bmp.Height == 176, "QR bitmap rendered");
    }

    private static void TestSequenceAndSetupJson()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "companian-seq-test.json");
        try
        {
            List<ClickStep> orig = new List<ClickStep>
            {
                new ClickStep { X = 123, Y = 456, Button = ClickButton.Right, DoubleClick = true, DelayMs = 250 }
            };
            Sequence.SaveFile(tmp, orig);
            List<ClickStep> loaded = Sequence.LoadFile(tmp);
            Assert(loaded.Count == 1 && loaded[0].X == 123 && loaded[0].DoubleClick, "Sequence round-trip");
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }

        List<SetupItem> items = new List<SetupItem>
        {
            new SetupItem { Name = "TestApp", WingetId = "Test.App", Checked = true },
            new SetupItem { Name = "Local", FilePath = @"C:\a\b.exe", Args = "/S", Checked = true }
        };
        List<SetupItem> parsed = SetupList.FromJson(SetupList.ToJson(items, true));
        Assert(parsed.Count == 2 && parsed[0].WingetId == "Test.App" && parsed[1].Args == "/S", "SetupList round-trip");
    }

    private static void TestElevatedShortcutSecurity()
    {
        string xml = ElevatedShortcut.BuildTaskXml(@"PC\Nedim&Co", @"C:\Apps\Companian <1>\Companian.exe");
        XmlDocument doc = new XmlDocument();
        doc.LoadXml(xml);
        Assert(xml.Contains("<RunLevel>HighestAvailable</RunLevel>"), "Task XML highest level");
        Assert(xml.Contains("<Triggers />"), "Task XML locale-independent");

        string localExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Companian\Companian.exe");
        Assert(ElevatedShortcut.IsUserWritableLocation(localExe), "LocalAppData flagged as user-writable");
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(pf))
            Assert(!ElevatedShortcut.IsUserWritableLocation(Path.Combine(pf, @"Companian\Companian.exe")), "Program Files allowed");
    }

    private static void TestDropUtilSecurity()
    {
        Assert(DropUtil.SanitizeFileName(@"..\..\evil.txt") == "evil.txt", "Backslash traversal sanitized");
        Assert(DropUtil.SanitizeFileName("../../secret/data.pdf") == "data.pdf", "Slash traversal sanitized");
        Assert(DropUtil.SanitizeFileName("CON.txt") == "_CON.txt", "Reserved CON.txt prefixed");
        Assert(DropUtil.SanitizeFileName("nul") == "_nul", "Reserved nul prefixed");
        Assert(DropUtil.SanitizeFileName("LPT1.exe") == "_LPT1.exe", "Reserved LPT1.exe prefixed");
        Assert(DropUtil.FixedTimeEquals("abc123", "abc123"), "FixedTimeEquals match");
        Assert(!DropUtil.FixedTimeEquals("abc123", "abc124"), "FixedTimeEquals mismatch");
        Assert(!DropUtil.FixedTimeEquals("abc", "abcd"), "FixedTimeEquals length mismatch");
        Assert(DropUtil.IsValidPeerEndpoint("https", 53317), "Valid HTTPS endpoint");
        Assert(!DropUtil.IsValidPeerEndpoint("file", 53317), "Reject file:// SSRF");
        Assert(!DropUtil.IsValidPeerEndpoint("http", 80), "Reject privileged port");
        Assert(DropUtil.IsPrivateIpv4("192.168.137.1"), "Hotspot IP private");
        Assert(!DropUtil.IsLanIpv4("8.8.8.8"), "Public IP rejected for discovery");

        string resDir = Path.Combine(Path.GetTempPath(), "companian-res-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(resDir);
        try
        {
            string t1, p1, t2, p2;
            DropUtil.ReserveUniquePaths(resDir, "photo.jpg", out t1, out p1);
            DropUtil.ReserveUniquePaths(resDir, "photo.jpg", out t2, out p2);
            Assert(t1 != t2 && p1 != p2, "ReserveUniquePaths returns distinct paths");
            Assert(File.Exists(p1) && File.Exists(p2), "ReserveUniquePaths creates .part reservations");

            File.SetLastWriteTimeUtc(p1, DateTime.UtcNow.AddHours(-25));
            DropUtil.CleanupStalePartFiles(resDir);
            Assert(!File.Exists(p1) && File.Exists(p2), "CleanupStalePartFiles deletes only >24h .part files");
        }
        finally { try { Directory.Delete(resDir, true); } catch { } }
    }

    private static void TestDropEndToEndSecurityAndFeatures()
    {
        string saveDir = Path.Combine(Path.GetTempPath(), "companian-drop-test-" + Guid.NewGuid().ToString("N"));
        string sendFile = Path.Combine(Path.GetTempPath(), "companian-send-" + Guid.NewGuid().ToString("N") + ".bin");
        Directory.CreateDirectory(saveDir);

        byte[] sampleBytes = new byte[96 * 1024 + 19];
        new Random(7).NextBytes(sampleBytes);
        File.WriteAllBytes(sendFile, sampleBytes);

        using (DropServer server = new DropServer())
        {
            string receivedText = null;
            server.TextReceived += delegate(string t, string s) { receivedText = t; };
            DropConfig cfg = new DropConfig
            {
                DeviceName = "SecTest-PC",
                Visibility = DropVisibility.Everyone,
                Approval = DropApproval.AutoForEveryone,
                Pin = "",
                SaveDir = saveDir,
                EnableLanDiscovery = false
            };
            server.UpdateConfig(cfg);
            server.SetSharedFiles(new[]
            {
                new DropSharedFile { Id = "dl1", FilePath = sendFile, FileName = "shared.bin", Size = sampleBytes.Length }
            });
            server.SetSharedText("https://example.com/hello");
            server.Start(53392);
            int port = server.Port;
            string key = server.AccessKey;

            try
            {
                // 1. Access key enforcement & cookie
                Assert(HttpStatus("http://127.0.0.1:" + port + "/", "GET", null, null) == 403, "GET / without ?k= returns 403");
                string setCookie;
                string html = HttpText("http://127.0.0.1:" + port + "/?k=" + key, "GET", null, null, out setCookie);
                Assert(html.Contains("Companian Drop") && html.Contains("SecTest-PC"), "GET / with valid key returns HTML");
                Assert(html.Contains("X-Drop-Key") && html.Contains("execCommand('copy')"), "Web Drop HTML includes X-Drop-Key and HTTP copy fallback");
                Assert(setCookie.Contains("companian_k=" + key) && setCookie.Contains("HttpOnly"), "Sets HttpOnly access cookie");

                FieldInfo mcField = typeof(DropServer).GetField("multicastClient", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert(mcField.GetValue(server) == null, "UDP multicast socket not opened when EnableLanDiscovery is false");

                // 2. CSRF / cross-origin Origin header blocked
                var badOrigin = new Dictionary<string, string>
                {
                    { "X-Drop-Key", key },
                    { "Origin", "http://evil.example" }
                };
                Assert(HttpStatus("http://127.0.0.1:" + port + "/web/files", "GET", null, badOrigin) == 403, "Cross-origin request blocked 403");

                // 3. Web Drop text sharing + ZIP download
                var keyHdr = new Dictionary<string, string> { { "X-Drop-Key", key } };
                string txtOut;
                string txtJson = HttpText("http://127.0.0.1:" + port + "/web/text", "GET", null, keyHdr, out txtOut);
                Assert(txtJson.Contains("https://example.com/hello"), "GET /web/text returns shared text");

                Assert(HttpStatus("http://127.0.0.1:" + port + "/web/text", "POST",
                    "{\"senderName\":\"Phone\",\"text\":\"selam\"}", keyHdr) == 200, "POST /web/text accepted");
                Assert(receivedText == "selam", "TextReceived event fired");

                byte[] zipBytes = HttpBytes("http://127.0.0.1:" + port + "/web/download-all.zip", keyHdr);
                using (MemoryStream ms = new MemoryStream(zipBytes))
                using (ZipArchive zip = new ZipArchive(ms, ZipArchiveMode.Read))
                {
                    Assert(zip.Entries.Count == 1 && zip.Entries[0].Name == "shared.bin", "ZIP archive contains shared.bin");
                    using (MemoryStream es = new MemoryStream())
                    using (Stream z = zip.Entries[0].Open())
                    {
                        z.CopyTo(es);
                        Assert(BytesEqual(sampleBytes, es.ToArray()), "ZIP entry bytes identical");
                    }
                }

                // 4. LocalSend v2 HTTPS SendFiles with SHA-256 verification
                DropPeer selfPeer = new DropPeer { Alias = "SecTest-PC", Ip = "127.0.0.1", Port = port, Protocol = "https", Fingerprint = server.Fingerprint };
                server.SendFiles(selfPeer, new[] { sendFile }, "", null);
                string receivedPath = Path.Combine(saveDir, Path.GetFileName(sendFile));
                Assert(File.Exists(receivedPath) && BytesEqual(sampleBytes, File.ReadAllBytes(receivedPath)), "HTTPS SendFiles verified");

                // 5. Single-use token & size limit enforcement on /web/prepare + /web/upload
                string prep = HttpText("http://127.0.0.1:" + port + "/web/prepare", "POST",
                    "{\"senderName\":\"Phone\",\"files\":[{\"name\":\"small.txt\",\"size\":5}]}", keyHdr, out txtOut);
                var prepObj = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(prep);
                string sid = (string)prepObj["sessionId"];
                var filesMap = (IDictionary<string, object>)prepObj["files"];
                string tok = (string)filesMap["f1"];
                string upUrl = "http://127.0.0.1:" + port + "/web/upload?sessionId=" + sid + "&fileId=f1&token=" + tok;
                Assert(HttpStatus(upUrl, "POST", "hello", keyHdr) == 200, "First upload succeeds");
                Assert(HttpStatus(upUrl, "POST", "hello", keyHdr) == 403, "Reused upload token blocked 403");

                string prepBig = HttpText("http://127.0.0.1:" + port + "/web/prepare", "POST",
                    "{\"senderName\":\"Phone\",\"files\":[{\"name\":\"tiny.txt\",\"size\":10}]}", keyHdr, out txtOut);
                var bigObj = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(prepBig);
                string bigSid = (string)bigObj["sessionId"];
                string bigTok = (string)((IDictionary<string, object>)bigObj["files"])["f1"];
                string bigUrl = "http://127.0.0.1:" + port + "/web/upload?sessionId=" + bigSid + "&fileId=f1&token=" + bigTok;
                Assert(HttpStatus(bigUrl, "POST", new string('X', 80000), keyHdr) == 413, "Oversized upload blocked 413");

                // 6. LocalSend name-spoofing blocked in ContactsOnly & >200 files rejected
                cfg.Visibility = DropVisibility.ContactsOnly;
                cfg.Contacts = new List<DropContact> { new DropContact { Name = "RealDevice", Fingerprint = "deadbeef1234" } };
                server.UpdateConfig(cfg);
                StringBuilder tooManySb = new StringBuilder("{\"info\":{\"alias\":\"AnyAlias\",\"fingerprint\":\"deadbeef1234\"},\"files\":{");
                for (int i = 0; i < 201; i++)
                {
                    if (i > 0) tooManySb.Append(',');
                    tooManySb.Append("\"f").Append(i).Append("\":{\"fileName\":\"a.txt\",\"size\":1}");
                }
                tooManySb.Append("}}");
                Assert(HttpStatus("https://127.0.0.1:" + port + "/api/localsend/v2/prepare-upload", "POST", tooManySb.ToString(), null) == 400,
                    "LocalSend prepare-upload rejects >200 files with 400");
                string spoofJson = "{\"info\":{\"alias\":\"RealDevice\",\"fingerprint\":\"attacker999\"},\"files\":{\"f1\":{\"fileName\":\"a.txt\",\"size\":1}}}";
                Assert(HttpStatus("https://127.0.0.1:" + port + "/api/localsend/v2/prepare-upload", "POST", spoofJson, null) == 403,
                    "Alias spoofing blocked when fingerprint does not match");
                string legitJson = "{\"info\":{\"alias\":\"AnyAlias\",\"fingerprint\":\"deadbeef1234\"},\"files\":{\"f1\":{\"fileName\":\"a.txt\",\"size\":1}}}";
                Assert(HttpStatus("https://127.0.0.1:" + port + "/api/localsend/v2/prepare-upload", "POST", legitJson, null) == 200,
                    "Matching cryptographic fingerprint accepted");

                // 7. PIN brute-force lockout (5 failures -> 6th returns 429) & auth cookie reused on POST
                cfg.Visibility = DropVisibility.Everyone;
                cfg.Pin = "7391";
                server.UpdateConfig(cfg);
                string authCookieHeader;
                HttpText("http://127.0.0.1:" + port + "/web/auth", "POST",
                    "{\"senderName\":\"CookiePhone\",\"pin\":\"7391\"}", keyHdr, out authCookieHeader);
                string authCookiePair = authCookieHeader.Split(';')[0].Trim();
                var cookieHdr = new Dictionary<string, string> { { "X-Drop-Key", key }, { "Cookie", authCookiePair } };
                Assert(HttpStatus("http://127.0.0.1:" + port + "/web/text", "POST",
                    "{\"text\":\"from-cookie\"}", cookieHdr) == 200, "POST /web/text accepts companian_auth cookie without PIN");
                Assert(HttpStatus("http://127.0.0.1:" + port + "/web/prepare", "POST",
                    "{\"files\":[{\"name\":\"c.txt\",\"size\":3}]}", cookieHdr) == 200, "POST /web/prepare accepts companian_auth cookie without PIN");

                for (int i = 0; i < 5; i++)
                {
                    Assert(HttpStatus("http://127.0.0.1:" + port + "/web/auth", "POST",
                        "{\"senderName\":\"Brute\",\"pin\":\"0000\"}", keyHdr) == 401, "Wrong PIN attempt " + (i + 1));
                }
                Assert(HttpStatus("http://127.0.0.1:" + port + "/web/auth", "POST",
                    "{\"senderName\":\"Brute\",\"pin\":\"7391\"}", keyHdr) == 429, "6th attempt locked out with 429");

                // 8. Visibility Off blocks ALL endpoints including / and /web/info
                cfg.Visibility = DropVisibility.Off;
                server.UpdateConfig(cfg);
                Assert(HttpStatus("http://127.0.0.1:" + port + "/?k=" + key, "GET", null, null) == 403, "Off blocks GET /");
                Assert(HttpStatus("http://127.0.0.1:" + port + "/web/info", "GET", null, keyHdr) == 403, "Off blocks /web/info");
                Assert(HttpStatus("https://127.0.0.1:" + port + "/api/localsend/v2/info", "GET", null, null) == 403, "Off blocks /api/localsend/v2/info");
            }
            finally
            {
                server.Stop();
                try { Directory.Delete(saveDir, true); } catch { }
                try { File.Delete(sendFile); } catch { }
            }
        }
    }

    private static void TestMainFormAllPagesLoadCleanly()
    {
        Settings s = new Settings();
        s.Set("language", "tr");
        s.Set("dr_vis", 0); // Do not start TCP listener during UI smoke test
        Lang.Set("tr");

        using (MainForm form = new MainForm(s, true))
        {
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            MethodInfo selectPage = typeof(MainForm).GetMethod("SelectPage", flags);
            MethodInfo applyTheme = typeof(MainForm).GetMethod("ApplyTheme", flags);
            FieldInfo navField = typeof(MainForm).GetField("navItems", flags);
            FieldInfo skipSaveField = typeof(MainForm).GetField("skipSave", flags);

            for (int i = 0; i < 7; i++)
                selectPage.Invoke(form, new object[] { i });

            var navItems = (System.Collections.IList)navField.GetValue(form);
            Assert(navItems.Count == 7, "Sidebar should contain 7 items, got " + navItems.Count);
            var dropItem = (System.Windows.Forms.Control)navItems[5];
            Assert(dropItem.Text.Contains("AirDrop"), "Drop sidebar item should mention AirDrop, got: " + dropItem.Text);

            foreach (string code in Lang.Codes)
                Lang.Set(code);
            Lang.Set("tr");

            applyTheme.Invoke(form, new object[] { false });
            applyTheme.Invoke(form, new object[] { true });

            // Theme switch with open ToastForm and WarningForm must not throw ArgumentException
            FieldInfo themeField = typeof(MainForm).GetField("theme", flags);
            FieldInfo warnField = typeof(MainForm).GetField("warnForm", flags);
            FieldInfo toastsField = typeof(MainForm).GetField("openToasts", flags);
            FieldInfo iconField = typeof(MainForm).GetField("appIcon", flags);
            Theme curTheme = (Theme)themeField.GetValue(form);
            Icon curIcon = (Icon)iconField.GetValue(form);
            ToastForm toast = new ToastForm(curTheme, "Reminder", "Theme test");
            WarningForm warn = new WarningForm(curTheme, curIcon);
            ((System.Collections.IList)toastsField.GetValue(form)).Add(toast);
            warnField.SetValue(form, warn);
            toast.Show();
            warn.Show();
            applyTheme.Invoke(form, new object[] { false });
            toast.Refresh();
            warn.Refresh();
            applyTheme.Invoke(form, new object[] { true });
            toast.Refresh();
            warn.Refresh();
            toast.Close();
            warn.Close();
            toast.Dispose();
            warn.Dispose();

            skipSaveField.SetValue(form, true);
        }
    }

    private static string HttpText(string url, string method, string body, Dictionary<string, string> headers, out string setCookie)
    {
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = method;
        req.KeepAlive = false;
        req.Timeout = 10000;
        ApplyHeaders(req, headers);
        if (body != null)
        {
            byte[] b = Encoding.UTF8.GetBytes(body);
            req.ContentType = "application/json";
            req.ContentLength = b.Length;
            using (Stream s = req.GetRequestStream()) s.Write(b, 0, b.Length);
        }
        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
        {
            setCookie = resp.Headers["Set-Cookie"] ?? "";
            return sr.ReadToEnd();
        }
    }

    private static byte[] HttpBytes(string url, Dictionary<string, string> headers)
    {
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.KeepAlive = false;
        ApplyHeaders(req, headers);
        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        using (MemoryStream ms = new MemoryStream())
        {
            resp.GetResponseStream().CopyTo(ms);
            return ms.ToArray();
        }
    }

    private static int HttpStatus(string url, string method, string body, Dictionary<string, string> headers)
    {
        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.KeepAlive = false;
            req.Timeout = 5000;
            ApplyHeaders(req, headers);
            if (body != null)
            {
                byte[] b = Encoding.UTF8.GetBytes(body);
                req.ContentType = body.StartsWith("{") ? "application/json" : "application/octet-stream";
                req.ContentLength = b.Length;
                using (Stream s = req.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                return (int)resp.StatusCode;
        }
        catch (WebException ex)
        {
            HttpWebResponse r = ex.Response as HttpWebResponse;
            if (r != null) return (int)r.StatusCode;
            throw;
        }
    }

    private static void ApplyHeaders(HttpWebRequest req, Dictionary<string, string> headers)
    {
        if (headers == null) return;
        foreach (KeyValuePair<string, string> kv in headers)
            req.Headers.Add(kv.Key, kv.Value);
    }

    private static bool BytesEqual(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }
}
