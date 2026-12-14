using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AC
{
    // AI helpers: the settings (ai.ini, with the API key encrypted), the models and their prices,
    // the HTTPS clients for the Claude API and for a local Ollama, and screenshots of the game window.
    // Nothing here runs unless the user turns AI on and presses Build, Pilot or Fix.

    /// <summary>The AI settings, kept in their own file (ai.ini) so macros, sessions and share codes never carry them.</summary>
    class AiConfig
    {
        // Local is the default: free, on this PC, and no account or key is linked to the app.
        // Paste = no AI in the app: Build and Fix copy a request for any AI chat, and read the answer pasted back.
        // Claude = the user's own Claude API key (optional, never needed).
        public const int ProviderClaude = 0, ProviderLocal = 1, ProviderOff = 2, ProviderPaste = 3;
        public int Provider = ProviderLocal;
        public int Model = 1;                       // index into AiModels.All (1 = Sonnet 5.5)
        string keyBlob = "";                        // the API key, encrypted with Windows DPAPI for this Windows user
        public string LocalUrl = "http://localhost:11434";
        public string LocalModel = "qwen3-vl:8b";
        public int MaxActions = 60;
        public int MaxSec = 180;
        public double MaxRunCost = 0.50;
        public double MonthCap = 5.00;
        public int RescueMax = 15;
        public bool AskEach;
        public bool OnlyFront = true;
        public bool UseMouse = true;
        public bool AllowType;
        public bool KeepLogs = true;
        public bool NoticeOk;
        public string Keys = "W A S D Space E M Shift Left Right";
        public string Window = "Roblox";
        public HashSet<int> RescueSlots = new HashSet<int>();
        public string SpentMonth = "";
        public double Spent;

        static readonly object fileLock = new object();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static AiConfig current;

        public static string FilePath { get { return Path.Combine(AppInfo.DataDir, "ai.ini"); } }
        public static string LogDir { get { return Path.Combine(AppInfo.DataDir, "AI runs"); } }

        /// <summary>The one copy everybody shares (loaded on first use).</summary>
        public static AiConfig Current
        {
            get
            {
                lock (fileLock) { if (current == null) current = Load(); return current; }
            }
        }

        public bool HasKey { get { return keyBlob.Length > 0; } }

        /// <summary>The API key, decrypted. Empty if none, or it can't be read here (another Windows user or PC).</summary>
        public string ApiKey { get { return AiVault.Unprotect(keyBlob); } }

        /// <summary>Stores a new key encrypted. False if Windows couldn't encrypt it (then nothing is stored).</summary>
        public bool SetKey(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0) { keyBlob = ""; Save(); return true; }
            string blob = AiVault.Protect(key);
            if (blob.Length == 0) return false;
            keyBlob = blob;
            Save();
            return true;
        }

        /// <summary>The key's last 4 characters, for "sk-ant-...3f9a" (never the whole key).</summary>
        public string KeyHint
        {
            get
            {
                string k = ApiKey;
                if (k.Length == 0) return HasKey ? "saved, but it can't be read on this PC" : "";
                return (k.StartsWith("sk-ant-", StringComparison.Ordinal) ? "sk-ant-" : "") + "••••••••" + k.Substring(Math.Max(0, k.Length - 4));
            }
        }

        public AiModels.Info ModelInfo { get { return AiModels.All[Math.Max(0, Math.Min(AiModels.All.Length - 1, Model))]; } }

        /// <summary>The AI can play live (Pilot and Rescue need it; copy and paste can't).</summary>
        public bool CanPlay { get { return Provider == ProviderLocal || Provider == ProviderClaude; } }

        /// <summary>Why AI can't run right now ("" = ready).</summary>
        public string Problem
        {
            get
            {
                if (Provider == ProviderOff) return "AI is off. Turn it on in AI settings.";
                if (Provider == ProviderPaste) return "";
                if (Provider == ProviderClaude && ApiKey.Length == 0) return HasKey ? "Your API key can't be read on this PC. Paste it again in AI settings." : "Paste your Claude API key in AI settings first.";
                if (Provider == ProviderLocal && (LocalUrl.Trim().Length == 0 || LocalModel.Trim().Length == 0)) return "Set the local AI address and model in AI settings.";
                if (Provider == ProviderClaude && MonthLeft <= 0) return "This month's AI spend limit ($" + MonthCap.ToString("0.00", Inv) + ") is used up. Raise it in AI settings.";
                return "";
            }
        }

        public double SpentThisMonth { get { return SpentMonth == MonthKey ? Spent : 0; } }
        public double MonthLeft { get { return MonthCap - SpentThisMonth; } }
        static string MonthKey { get { return DateTime.Now.ToString("yyyy-MM", Inv); } }

        public void AddCost(double c)
        {
            if (c <= 0) return;
            lock (fileLock)
            {
                if (SpentMonth != MonthKey) { SpentMonth = MonthKey; Spent = 0; }
                Spent += c;
            }
            Save();
        }

        /// <summary>The keys the AI may press, as virtual-key codes (Win, Alt and Esc never).</summary>
        public HashSet<int> AllowedVks()
        {
            var set = new HashSet<int>();
            foreach (var part in (Keys ?? "").Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int vk = MacroScript.KeyByName(part);
                if (vk < 0 && part.Length == 1 && char.IsLetterOrDigit(part[0])) vk = char.ToUpperInvariant(part[0]);
                if (vk > 0 && !AiModels.NeverKeys.Contains(vk)) set.Add(vk);
            }
            return set;
        }

        static AiConfig Load()
        {
            var c = new AiConfig();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim(), v = raw.Substring(eq + 1);
                    int i; double d;
                    switch (k)
                    {
                        case "provider": if (int.TryParse(v, out i)) c.Provider = Math.Max(0, Math.Min(3, i)); break;
                        case "model": if (int.TryParse(v, out i)) c.Model = Math.Max(0, Math.Min(AiModels.All.Length - 1, i)); break;
                        case "key": c.keyBlob = v.Trim(); break;
                        case "localUrl": c.LocalUrl = v.Trim(); break;
                        case "localModel": c.LocalModel = v.Trim(); break;
                        case "maxActions": if (int.TryParse(v, out i)) c.MaxActions = Math.Max(1, Math.Min(500, i)); break;
                        case "maxSec": if (int.TryParse(v, out i)) c.MaxSec = Math.Max(10, Math.Min(3600, i)); break;
                        case "maxRunCost": if (double.TryParse(v, NumberStyles.Float, Inv, out d)) c.MaxRunCost = Math.Max(0.01, Math.Min(50, d)); break;
                        case "monthCap": if (double.TryParse(v, NumberStyles.Float, Inv, out d)) c.MonthCap = Math.Max(0, Math.Min(1000, d)); break;
                        case "rescueMax": if (int.TryParse(v, out i)) c.RescueMax = Math.Max(1, Math.Min(100, i)); break;
                        case "askEach": c.AskEach = v == "1"; break;
                        case "onlyFront": c.OnlyFront = v == "1"; break;
                        case "useMouse": c.UseMouse = v == "1"; break;
                        case "allowType": c.AllowType = v == "1"; break;
                        case "keepLogs": c.KeepLogs = v == "1"; break;
                        case "noticeOk": c.NoticeOk = v == "1"; break;
                        case "keys": c.Keys = v.Trim(); break;
                        case "window": c.Window = v.Trim(); break;
                        case "rescue":
                            foreach (var s in v.Split(',')) if (int.TryParse(s, out i) && i >= 0) c.RescueSlots.Add(i);
                            break;
                        case "spentMonth": c.SpentMonth = v.Trim(); break;
                        case "spent": if (double.TryParse(v, NumberStyles.Float, Inv, out d)) c.Spent = Math.Max(0, d); break;
                    }
                }
            }
            catch (Exception ex) { Log.Error(ex, "AI settings load"); }
            return c;
        }

        public void Save()
        {
            lock (fileLock)
            {
                try
                {
                    Directory.CreateDirectory(AppInfo.DataDir);
                    var lines = new[]
                    {
                        "provider=" + Provider, "model=" + Model, "key=" + keyBlob,
                        "localUrl=" + LocalUrl, "localModel=" + LocalModel,
                        "maxActions=" + MaxActions, "maxSec=" + MaxSec,
                        "maxRunCost=" + MaxRunCost.ToString("0.###", Inv), "monthCap=" + MonthCap.ToString("0.###", Inv), "rescueMax=" + RescueMax,
                        "askEach=" + (AskEach ? 1 : 0), "onlyFront=" + (OnlyFront ? 1 : 0), "useMouse=" + (UseMouse ? 1 : 0),
                        "allowType=" + (AllowType ? 1 : 0), "keepLogs=" + (KeepLogs ? 1 : 0), "noticeOk=" + (NoticeOk ? 1 : 0),
                        "keys=" + Keys, "window=" + Window,
                        "rescue=" + string.Join(",", RescueSlots.OrderBy(x => x)),
                        "spentMonth=" + SpentMonth, "spent=" + Spent.ToString("0.######", Inv)
                    };
                    string tmp = FilePath + ".tmp";
                    File.WriteAllLines(tmp, lines, new UTF8Encoding(false));
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                    else File.Move(tmp, FilePath);
                }
                catch (Exception ex) { Log.Error(ex, "AI settings save"); }
            }
        }
    }

    /// <summary>Encrypts the API key with Windows DPAPI: only this Windows user on this PC can read it back.</summary>
    static class AiVault
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Blob { public int Size; public IntPtr Data; }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(ref Blob input, string desc, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);
        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptUnprotectData(ref Blob input, IntPtr desc, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);

        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Autoclicker AI key v1");
        const int UiForbidden = 0x1;

        public static string Protect(string text)
        {
            try { return Convert.ToBase64String(Run(Encoding.UTF8.GetBytes(text), true)); }
            catch { return ""; }
        }

        public static string Unprotect(string blob)
        {
            if (string.IsNullOrEmpty(blob)) return "";
            try { return Encoding.UTF8.GetString(Run(Convert.FromBase64String(blob), false)); }
            catch { return ""; }
        }

        static byte[] Run(byte[] data, bool protect)
        {
            var inB = new Blob(); var entB = new Blob(); var outB = new Blob();
            var hIn = GCHandle.Alloc(data, GCHandleType.Pinned);
            var hEnt = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
            try
            {
                inB.Size = data.Length; inB.Data = hIn.AddrOfPinnedObject();
                entB.Size = Entropy.Length; entB.Data = hEnt.AddrOfPinnedObject();
                bool ok = protect
                    ? CryptProtectData(ref inB, "Autoclicker", ref entB, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref outB)
                    : CryptUnprotectData(ref inB, IntPtr.Zero, ref entB, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref outB);
                if (!ok) throw new InvalidOperationException("DPAPI failed");
                var res = new byte[outB.Size];
                Marshal.Copy(outB.Data, res, 0, outB.Size);
                return res;
            }
            finally
            {
                hIn.Free(); hEnt.Free();
                if (outB.Data != IntPtr.Zero) LocalFree(outB.Data);
            }
        }
    }

    /// <summary>The Claude models the app offers, with their prices (USD per million tokens).</summary>
    static class AiModels
    {
        public class Info
        {
            public string Id, Name, Short;
            public double In, Out, CacheRead, CacheWrite;
            public bool Fallbacks;   // server-side refusal fallbacks exist for this model
        }

        // prices from https://platform.claude.com/docs/en/about-claude/pricing (December 2026)
        public static readonly Info[] All =
        {
            new Info { Id = "claude-haiku-5-5", Name = "Haiku 5.5", Short = "fast, cheapest", In = 0.10, Out = 0.50, CacheRead = 0.01, CacheWrite = 0.125 },
            new Info { Id = "claude-sonnet-5-5", Name = "Sonnet 5.5", Short = "balanced", In = 2, Out = 10, CacheRead = 0.10, CacheWrite = 2.50, Fallbacks = true },
            new Info { Id = "claude-opus-5-5", Name = "Opus 5.5", Short = "best", In = 4, Out = 20, CacheRead = 0.20, CacheWrite = 5, Fallbacks = true },
        };

        /// <summary>Keys the AI may never press: Win, Alt, Esc (the stop key), and the Alt+F4 / Alt+Tab family.</summary>
        public static readonly HashSet<int> NeverKeys = new HashSet<int> { 0x5B, 0x5C, 0x12, 0xA4, 0xA5, 0x1B, 0x73, 0x09, 0x2C };

        public static double Cost(Info m, long input, long output, long cacheRead, long cacheWrite)
        {
            return (input * m.In + output * m.Out + cacheRead * m.CacheRead + cacheWrite * m.CacheWrite) / 1000000.0;
        }
    }

    // ---------------- talking to the AI ----------------

    /// <summary>One tool the AI may call: a name, what it does, and its JSON schema.</summary>
    class AiTool
    {
        public string Name, Description;
        public Dictionary<string, object> Schema;
    }

    class AiCall
    {
        public string Id, Name;
        public Dictionary<string, object> Input = new Dictionary<string, object>();
        public string Str(string k) { object v; return Input.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        public int Int(string k, int def)
        {
            object v;
            if (!Input.TryGetValue(k, out v) || v == null) return def;
            try { return (int)Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture)); } catch { return def; }
        }
        public bool Bool(string k) { object v; return Input.TryGetValue(k, out v) && v is bool && (bool)v; }
    }

    class AiReply
    {
        public string Text = "";
        public List<AiCall> Calls = new List<AiCall>();
        public string Stop = "";
        public double Cost;
        public List<object> Assistant;   // the reply's content blocks, sent back unchanged in the next request
        public string Error;             // set when the call failed (the rest is empty)
    }

    /// <summary>A conversation kept in the Claude message format (content blocks); the local client converts it.</summary>
    class AiChat
    {
        public string System = "";
        public List<Dictionary<string, object>> Messages = new List<Dictionary<string, object>>();
        public List<AiTool> Tools = new List<AiTool>();
        public Dictionary<string, object> Schema;   // structured JSON answer (Build / Fix), or null
        public string Effort = "medium";
        public int MaxTokens = 16000;

        public static Dictionary<string, object> Text(string t) { return new Dictionary<string, object> { { "type", "text" }, { "text", t } }; }
        public static Dictionary<string, object> Image(string jpeg64)
        {
            return new Dictionary<string, object>
            {
                { "type", "image" },
                { "source", new Dictionary<string, object> { { "type", "base64" }, { "media_type", "image/jpeg" }, { "data", jpeg64 } } }
            };
        }
        public static Dictionary<string, object> Result(string id, string text, bool error = false)
        {
            var d = new Dictionary<string, object> { { "type", "tool_result" }, { "tool_use_id", id }, { "content", text } };
            if (error) d["is_error"] = true;
            return d;
        }

        public void User(params Dictionary<string, object>[] blocks) { Messages.Add(new Dictionary<string, object> { { "role", "user" }, { "content", blocks.Cast<object>().ToList() } }); }
        public void User(List<object> blocks) { Messages.Add(new Dictionary<string, object> { { "role", "user" }, { "content", blocks } }); }
        public void Assistant(List<object> blocks) { Messages.Add(new Dictionary<string, object> { { "role", "assistant" }, { "content", blocks } }); }
    }

    abstract class AiClient
    {
        /// <summary>Sends the chat; gives up early when <paramref name="alive"/> turns false (Stop pressed).</summary>
        public abstract AiReply Send(AiChat chat, Func<bool> alive);

        public static AiClient For(AiConfig c)
        {
            if (c.Provider == AiConfig.ProviderLocal) return new OllamaClient(c.LocalUrl, c.LocalModel);
            return new ClaudeClient(c.ApiKey, c.ModelInfo);
        }

        internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };

        /// <summary>POSTs JSON, polling <paramref name="alive"/> so Stop aborts at once. Gives the status and body.</summary>
        protected static int Post(string url, string body, Dictionary<string, string> headers, Func<bool> alive, int timeoutMs, out string text)
        {
            text = "";
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.UserAgent = AppInfo.Name + "/" + AppInfo.Version;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            foreach (var kv in headers) req.Headers[kv.Key] = kv.Value;
            byte[] data = Encoding.UTF8.GetBytes(body);
            req.ContentLength = data.Length;
            using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            var ar = req.BeginGetResponse(null, null);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!ar.AsyncWaitHandle.WaitOne(50))
            {
                if (!alive() || sw.ElapsedMilliseconds > timeoutMs) { try { req.Abort(); } catch { } return -1; }
            }
            HttpWebResponse resp;
            try { resp = (HttpWebResponse)req.EndGetResponse(ar); }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null) { text = ex.Message; return 0; }
            }
            using (resp)
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                text = sr.ReadToEnd();
                int code = (int)resp.StatusCode;
                if (code == 429 || code >= 500)
                {
                    int wait;
                    if (int.TryParse(resp.Headers["retry-after"] ?? "", out wait)) text = "retry-after:" + Math.Max(1, Math.Min(30, wait)) + "|" + text;
                }
                return code;
            }
        }

        protected static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
        protected static IEnumerable<object> Arr(object o) { var a = o as System.Collections.IEnumerable; return a == null || o is string ? Enumerable.Empty<object>() : a.Cast<object>(); }
        protected static long Num(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0; }
        protected static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
    }

    /// <summary>The Claude Messages API over plain HTTPS (the Mono build can't take the official SDK package).</summary>
    class ClaudeClient : AiClient
    {
        internal static string Url = "https://api.anthropic.com/v1/messages";
        static volatile bool plain;   // the API refused the optional extras once: leave them out from now on
        readonly string key;
        readonly AiModels.Info model;

        public ClaudeClient(string key, AiModels.Info model) { this.key = key; this.model = model; }

        public override AiReply Send(AiChat chat, Func<bool> alive)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (!alive()) return new AiReply { Error = "stopped" };
                var body = new Dictionary<string, object>
                {
                    { "model", model.Id },
                    { "max_tokens", chat.MaxTokens },
                    { "system", chat.System },
                    { "messages", chat.Messages },
                };
                var oc = new Dictionary<string, object> { { "effort", chat.Effort } };
                if (chat.Schema != null) oc["format"] = new Dictionary<string, object> { { "type", "json_schema" }, { "schema", chat.Schema } };
                body["output_config"] = oc;
                if (chat.Tools.Count > 0)
                    body["tools"] = chat.Tools.Select(t => (object)new Dictionary<string, object>
                    {
                        { "name", t.Name }, { "description", t.Description }, { "input_schema", t.Schema }
                    }).ToList();
                var headers = new Dictionary<string, string> { { "x-api-key", key }, { "anthropic-version", "2023-06-01" } };
                if (!plain)
                {
                    body["cache_control"] = new Dictionary<string, object> { { "type", "ephemeral" } };   // caches the growing conversation
                    if (model.Fallbacks) { body["fallbacks"] = "default"; headers["anthropic-beta"] = "server-side-fallback-2026-07-01"; }
                }
                string text;
                int code;
                try { code = Post(Url, Json.Serialize(body), headers, alive, 120000, out text); }
                catch (Exception ex) { return new AiReply { Error = "Couldn't reach the Claude API: " + ex.Message }; }
                if (code == -1) return new AiReply { Error = alive() ? "The AI took too long to answer" : "stopped" };
                if (code == 0) return new AiReply { Error = "Couldn't reach the Claude API: " + text };
                if (code == 200) return Parse(text);
                if (code == 400 && !plain && (text.Contains("fallback") || text.Contains("beta") || text.Contains("cache_control"))) { plain = true; continue; }
                if (code == 429 || code >= 500)
                {
                    int wait = 2 << attempt;
                    if (text.StartsWith("retry-after:", StringComparison.Ordinal)) int.TryParse(text.Substring(12, text.IndexOf('|') - 12), out wait);
                    for (int i = 0; i < wait * 20 && alive(); i++) Thread.Sleep(50);
                    continue;
                }
                return new AiReply { Error = Explain(code, text) };
            }
            return new AiReply { Error = "The Claude API is busy right now. Try again in a minute." };
        }

        static string Explain(int code, string text)
        {
            string msg = "";
            try { msg = Str(Obj(Obj(Json.DeserializeObject(text))["error"]), "message"); } catch { }
            if (code == 401) return "The API key was refused. Check it in AI settings.";
            if (code == 403) return "This API key isn't allowed to use " + "that model" + (msg.Length > 0 ? ": " + msg : "");
            if (code == 402 || msg.IndexOf("credit", StringComparison.OrdinalIgnoreCase) >= 0) return "Your Claude API account is out of credits. Add some in the Claude Console.";
            return "The Claude API said no (" + code + ")" + (msg.Length > 0 ? ": " + msg : "");
        }

        AiReply Parse(string text)
        {
            var r = new AiReply();
            var d = Obj(Json.DeserializeObject(text));
            if (d == null) return new AiReply { Error = "The AI's answer couldn't be read" };
            r.Stop = Str(d, "stop_reason");
            var u = Obj(d.ContainsKey("usage") ? d["usage"] : null);
            r.Cost = AiModels.Cost(model, Num(u, "input_tokens"), Num(u, "output_tokens"), Num(u, "cache_read_input_tokens"), Num(u, "cache_creation_input_tokens"));
            r.Assistant = Arr(d.ContainsKey("content") ? d["content"] : null).ToList();
            var sb = new StringBuilder();
            foreach (var o in r.Assistant)
            {
                var b = Obj(o);
                string type = Str(b, "type");
                if (type == "text") sb.Append(Str(b, "text"));
                else if (type == "tool_use")
                    r.Calls.Add(new AiCall { Id = Str(b, "id"), Name = Str(b, "name"), Input = Obj(b["input"]) ?? new Dictionary<string, object>() });
            }
            r.Text = sb.ToString().Trim();
            if (r.Stop == "refusal") r.Error = "The AI declined this request.";
            return r;
        }
    }

    /// <summary>A local model through Ollama (http://localhost:11434). Free per run; needs a vision model that can use tools.</summary>
    class OllamaClient : AiClient
    {
        readonly string url, model;
        public OllamaClient(string url, string model) { this.url = (url ?? "").TrimEnd('/'); this.model = model; }

        public override AiReply Send(AiChat chat, Func<bool> alive)
        {
            var msgs = new List<object> { new Dictionary<string, object> { { "role", "system" }, { "content", chat.System } } };
            foreach (var m in chat.Messages)
            {
                string role = (string)m["role"];
                var blocks = Arr(m["content"]).Select(Obj).Where(b => b != null).ToList();
                if (role == "assistant")
                {
                    var calls = blocks.Where(b => Str(b, "type") == "tool_use")
                        .Select(b => (object)new Dictionary<string, object> { { "function", new Dictionary<string, object> { { "name", Str(b, "name") }, { "arguments", b["input"] } } } }).ToList();
                    var am = new Dictionary<string, object> { { "role", "assistant" }, { "content", string.Join("\n", blocks.Where(b => Str(b, "type") == "text").Select(b => Str(b, "text"))) } };
                    if (calls.Count > 0) am["tool_calls"] = calls;
                    msgs.Add(am);
                    continue;
                }
                // tool results become "tool" messages; text and images go in one user message after them
                foreach (var b in blocks.Where(b => Str(b, "type") == "tool_result"))
                    msgs.Add(new Dictionary<string, object> { { "role", "tool" }, { "content", Str(b, "content") } });
                var texts = blocks.Where(b => Str(b, "type") == "text").Select(b => Str(b, "text")).ToList();
                var imgs = blocks.Where(b => Str(b, "type") == "image").Select(b => (object)Str(Obj(b["source"]), "data")).ToList();
                if (texts.Count > 0 || imgs.Count > 0)
                {
                    var um = new Dictionary<string, object> { { "role", "user" }, { "content", string.Join("\n", texts) } };
                    if (imgs.Count > 0) um["images"] = imgs;
                    msgs.Add(um);
                }
            }
            var body = new Dictionary<string, object> { { "model", model }, { "messages", msgs }, { "stream", false } };
            if (chat.Schema != null) body["format"] = chat.Schema;
            if (chat.Tools.Count > 0)
                body["tools"] = chat.Tools.Select(t => (object)new Dictionary<string, object>
                {
                    { "type", "function" },
                    { "function", new Dictionary<string, object> { { "name", t.Name }, { "description", t.Description }, { "parameters", t.Schema } } }
                }).ToList();
            string text;
            int code;
            try { code = Post(url + "/api/chat", Json.Serialize(body), new Dictionary<string, string>(), alive, 300000, out text); }
            catch (Exception ex) { return new AiReply { Error = "Couldn't reach the local AI at " + url + ": " + ex.Message + ". Is Ollama running?" }; }
            if (code == -1) return new AiReply { Error = alive() ? "The local AI took too long to answer" : "stopped" };
            if (code == 0) return new AiReply { Error = "Couldn't reach the local AI at " + url + ". Is Ollama running?" };
            if (code == 404) return new AiReply { Error = "The local AI doesn't have the model \"" + model + "\". Run: ollama pull " + model };
            if (code != 200)
            {
                string err = "";
                try { err = Str(Obj(Json.DeserializeObject(text)), "error"); } catch { }
                return new AiReply { Error = "The local AI said no (" + code + ")" + (err.Length > 0 ? ": " + err : "") };
            }
            var d = Obj(Json.DeserializeObject(text));
            var msg = Obj(d != null && d.ContainsKey("message") ? d["message"] : null);
            var r = new AiReply { Stop = "end_turn", Assistant = new List<object>() };
            r.Text = Str(msg, "content").Trim();
            if (r.Text.Length > 0) r.Assistant.Add(AiChat.Text(r.Text));
            int n = 0;
            foreach (var tc in Arr(msg != null && msg.ContainsKey("tool_calls") ? msg["tool_calls"] : null))
            {
                var f = Obj(Obj(tc)["function"]);
                if (f == null) continue;
                object args = f.ContainsKey("arguments") ? f["arguments"] : null;
                var input = Obj(args);
                if (input == null && args is string) { try { input = Obj(Json.DeserializeObject((string)args)); } catch { } }
                var call = new AiCall { Id = "local_" + (++n) + "_" + Environment.TickCount, Name = Str(f, "name"), Input = input ?? new Dictionary<string, object>() };
                r.Calls.Add(call);
                r.Assistant.Add(new Dictionary<string, object> { { "type", "tool_use" }, { "id", call.Id }, { "name", call.Name }, { "input", call.Input } });
            }
            if (r.Calls.Count > 0) r.Stop = "tool_use";
            return r;
        }
    }

    // ---------------- the game window ----------------

    /// <summary>A screenshot of the game window: full size (for cutting pictures) and small (for the AI).</summary>
    class AiShot : IDisposable
    {
        public Bitmap Full, Small;
        public Rectangle Screen;   // where the window's inside is on the desktop
        public string Jpeg64 = "";
        public int[] Thumb;        // 32 x 18 grey levels, to tell whether the screen changed

        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        public const int MaxW = 1280, MaxH = 800;

        /// <summary>Takes the window's inside (null if it's gone, minimized or tiny).</summary>
        public static AiShot Take(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd)) return null;
                RECT r;
                if (!GetClientRect(hwnd, out r)) return null;
                var p = new Point(0, 0);
                ClientToScreen(hwnd, ref p);
                var area = new Rectangle(p.X, p.Y, r.R - r.L, r.B - r.T);
                if (area.Width < 40 || area.Height < 40) return null;
                return Take(area);
            }
            catch { return null; }
        }

        public static AiShot Take(Rectangle area)
        {
            var s = new AiShot { Screen = area, Full = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb) };
            using (var g = Graphics.FromImage(s.Full)) g.CopyFromScreen(area.X, area.Y, 0, 0, area.Size, CopyPixelOperation.SourceCopy);
            s.Finish();
            return s;
        }

        /// <summary>Makes the small copy (fits 1280 x 800), its JPEG text and the change-check thumbnail.</summary>
        public void Finish()
        {
            double k = Math.Min(1.0, Math.Min(MaxW / (double)Full.Width, MaxH / (double)Full.Height));
            int w = Math.Max(1, (int)Math.Round(Full.Width * k)), h = Math.Max(1, (int)Math.Round(Full.Height * k));
            Small = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(Small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(Full, 0, 0, w, h);
            }
            Jpeg64 = Jpeg(Small);
            using (var t = new Bitmap(32, 18, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(t)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(Small, 0, 0, 32, 18); }
                Thumb = new int[32 * 18];
                for (int y = 0; y < 18; y++)
                    for (int x = 0; x < 32; x++) { var c = t.GetPixel(x, y); Thumb[y * 32 + x] = (c.R * 3 + c.G * 6 + c.B) / 10; }
            }
        }

        public static string Jpeg(Image img)
        {
            var enc = ImageCodecInfo.GetImageEncoders().FirstOrDefault(e => e.MimeType == "image/jpeg");
            using (var ms = new MemoryStream())
            {
                if (enc != null)
                    using (var ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L);
                        img.Save(ms, enc, ep);
                    }
                else img.Save(ms, ImageFormat.Jpeg);
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        /// <summary>How different two screens look, 0 (same) to 255.</summary>
        public static double Diff(AiShot a, AiShot b)
        {
            if (a == null || b == null || a.Thumb == null || b.Thumb == null) return 255;
            double sum = 0;
            for (int i = 0; i < a.Thumb.Length; i++) sum += Math.Abs(a.Thumb[i] - b.Thumb[i]);
            return sum / a.Thumb.Length;
        }

        /// <summary>A spot in the small picture (what the AI saw) on the desktop.</summary>
        public Point ToScreen(int x, int y)
        {
            double kx = Full.Width / (double)Small.Width, ky = Full.Height / (double)Small.Height;
            x = Math.Max(0, Math.Min(Small.Width - 1, x));
            y = Math.Max(0, Math.Min(Small.Height - 1, y));
            return new Point(Screen.X + (int)Math.Round(x * kx), Screen.Y + (int)Math.Round(y * ky));
        }

        /// <summary>A box in the small picture, cut out of the full-size one (null if it's too small).</summary>
        public Bitmap Cut(int x, int y, int w, int h)
        {
            double kx = Full.Width / (double)Small.Width, ky = Full.Height / (double)Small.Height;
            var r = Rectangle.Intersect(new Rectangle((int)Math.Round(x * kx), (int)Math.Round(y * ky), (int)Math.Round(w * kx), (int)Math.Round(h * ky)),
                                        new Rectangle(0, 0, Full.Width, Full.Height));
            if (r.Width < 6 || r.Height < 6) return null;
            return Full.Clone(r, PixelFormat.Format24bppRgb);
        }

        public void Dispose()
        {
            if (Full != null) Full.Dispose();
            if (Small != null) Small.Dispose();
            Full = Small = null;
        }
    }

    /// <summary>Saves pictures the AI cut into the Images folder (in an "AI" folder), with names no other picture has.</summary>
    static class AiPictures
    {
        public static string Folder { get { return Path.Combine(AppInfo.ImagesDir, "AI"); } }

        public static string CleanName(string name)
        {
            name = Settings.CleanName(name ?? "").Replace("\"", "").Trim();
            if (name.Length > 40) name = name.Substring(0, 40).Trim();
            return name.Length == 0 ? "AI picture" : name;
        }

        /// <summary>Saves it and gives the name it got ("Shop door", or "Shop door 2" if that's taken).</summary>
        public static string Save(Bitmap bmp, string wanted)
        {
            string name = CleanName(wanted);
            Directory.CreateDirectory(Folder);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var f in Directory.EnumerateFiles(AppInfo.ImagesDir, "*", SearchOption.AllDirectories))
                    taken.Add(Path.GetFileNameWithoutExtension(f));
            }
            catch { }
            string pick = name;
            for (int i = 2; taken.Contains(pick); i++) pick = name + " " + i;
            bmp.Save(Path.Combine(Folder, pick + ".png"), ImageFormat.Png);
            return pick;
        }
    }
}
