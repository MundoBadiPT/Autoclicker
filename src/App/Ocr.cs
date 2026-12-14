using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace AC
{
    /// <summary>
    /// Reads text on screen with the OCR built into Windows 10 and 11 (Windows.Media.Ocr).
    /// The app targets .NET Framework 4.8 and is built with Mono, which can't reference WinRT metadata,
    /// so this talks to WinRT directly: activation factories from combase.dll and calls through the
    /// interfaces' method tables (the layouts are fixed by the Windows SDK).
    /// Needs an OCR language installed in Windows (any language with "Optical character recognition"
    /// in Settings > Time and language > Language). Without one, <see cref="Available"/> is false.
    /// </summary>
    static class Ocr
    {
        [DllImport("combase.dll", PreserveSig = true)]
        static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", PreserveSig = true)]
        static extern int RoInitialize(int type);
        [DllImport("combase.dll", PreserveSig = true, CharSet = CharSet.Unicode)]
        static extern int WindowsCreateString(string s, int len, out IntPtr hstring);
        [DllImport("combase.dll", PreserveSig = true)]
        static extern int WindowsDeleteString(IntPtr hstring);
        [DllImport("combase.dll", PreserveSig = true)]
        static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out int len);

        // interface ids (Windows SDK)
        static Guid IID_IOcrEngineStatics = new Guid("5bffa85a-3384-3540-9940-699120d428a8");
        static Guid IID_IOcrResult = new Guid("9bd235b2-175b-3d6a-92e2-388c206e2f63");
        static Guid IID_ISoftwareBitmapStatics = new Guid("df0385db-672f-4a9d-806e-c2442f343e86");
        static Guid IID_ICryptographicBufferStatics = new Guid("320b7e22-3cb0-4cdf-8663-1d28910065eb");
        static Guid IID_IAsyncInfo = new Guid("00000036-0000-0000-c000-000000000046");

        // method table slots (0-5 are IUnknown + IInspectable)
        const int Slot_TryCreateFromUserProfileLanguages = 10;  // IOcrEngineStatics
        const int Slot_RecognizeAsync = 6;                      // IOcrEngine
        const int Slot_ResultText = 8;                          // IOcrResult.Text
        const int Slot_CreateCopyFromBuffer = 9;                // ISoftwareBitmapStatics
        const int Slot_CreateFromByteArray = 9;                 // ICryptographicBufferStatics
        const int Slot_AsyncStatus = 7;                         // IAsyncInfo.Status
        const int Slot_GetResults = 8;                          // IAsyncOperation<T>.GetResults
        const int Bgra8 = 87;                                   // BitmapPixelFormat.Bgra8

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnOut(IntPtr self, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnInOut(IntPtr self, IntPtr arg, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnStatus(IntPtr self, out int status);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnFromBytes(IntPtr self, uint len, byte[] data, out IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnCopyFromBuffer(IntPtr self, IntPtr buffer, int format, int w, int h, out IntPtr bitmap);

        static readonly object gate = new object();
        static IntPtr engine, bitmaps, buffers;   // kept for the whole session
        static bool tried;
        static string problem;

        static T Method<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr vtbl = Marshal.ReadIntPtr(obj);
            IntPtr fn = Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(fn, typeof(T));
        }

        static void Check(int hr, string what) { if (hr < 0) throw new COMException(what + " failed", hr); }

        static IntPtr Factory(string cls, Guid iid)
        {
            IntPtr h;
            Check(WindowsCreateString(cls, cls.Length, out h), "WindowsCreateString");
            try
            {
                IntPtr f;
                Check(RoGetActivationFactory(h, ref iid, out f), cls);
                return f;
            }
            finally { WindowsDeleteString(h); }
        }

        /// <summary>Runs <paramref name="work"/> on a multithreaded apartment thread (WinRT objects here live there).</summary>
        static T InMta<T>(Func<T> work)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.MTA) return work();
            T result = default(T);
            Exception err = null;
            var t = new Thread(() => { try { result = work(); } catch (Exception ex) { err = ex; } }) { IsBackground = true, Name = "OCR" };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            if (!t.Join(8000)) throw new TimeoutException("OCR took too long");
            if (err != null) throw err;
            return result;
        }

        static bool EnsureEngine()
        {
            if (tried) return engine != IntPtr.Zero;
            tried = true;
            try
            {
                try { RoInitialize(1); } catch { }   // multithreaded; "already initialized" is fine
                IntPtr statics = Factory("Windows.Media.Ocr.OcrEngine", IID_IOcrEngineStatics);
                try
                {
                    IntPtr e;
                    Check(Method<FnOut>(statics, Slot_TryCreateFromUserProfileLanguages)(statics, out e), "TryCreateFromUserProfileLanguages");
                    if (e == IntPtr.Zero) { problem = "No OCR language is installed in Windows (Settings > Time and language > Language)"; return false; }
                    engine = e;
                }
                finally { Marshal.Release(statics); }
                bitmaps = Factory("Windows.Graphics.Imaging.SoftwareBitmap", IID_ISoftwareBitmapStatics);
                buffers = Factory("Windows.Security.Cryptography.CryptographicBuffer", IID_ICryptographicBufferStatics);
                return true;
            }
            catch (DllNotFoundException) { problem = "Reading text needs Windows 10 or 11"; }
            catch (EntryPointNotFoundException) { problem = "Reading text needs Windows 10 or 11"; }
            catch (Exception ex) { problem = "Windows OCR isn't available: " + ex.Message; }
            if (engine != IntPtr.Zero) { Marshal.Release(engine); engine = IntPtr.Zero; }
            Log.Info(problem);
            return false;
        }

        /// <summary>True if Windows OCR can be used. <see cref="Problem"/> says why not.</summary>
        public static bool Available
        {
            get { lock (gate) { try { return InMta(() => EnsureEngine()); } catch (Exception ex) { problem = ex.Message; return false; } } }
        }

        public static string Problem { get { return problem ?? ""; } }

        /// <summary>The text in a part of the screen, or null if OCR isn't available or failed.</summary>
        public static string ReadScreen(Rectangle area)
        {
            if (area.Width < 2 || area.Height < 2) return null;
            using (var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
            {
                try { using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Location, Point.Empty, area.Size); }
                catch { return null; }   // locked screen, UAC prompt
                return ReadImage(shot);
            }
        }

        /// <summary>The text in a picture, or null if OCR isn't available or failed.</summary>
        public static string ReadImage(Bitmap img)
        {
            lock (gate)
            {
                try { return InMta(() => EnsureEngine() ? Recognize(Prepare(img)) : null); }
                catch (Exception ex) { problem = ex.Message; Log.Info("OCR: " + ex.Message); return null; }
            }
        }

        /// <summary>Small game text reads much better bigger: scale up to about 60 px tall, on a plain bitmap.</summary>
        static Bitmap Prepare(Bitmap src)
        {
            float k = src.Height < 60 ? Math.Min(4f, 60f / Math.Max(1, src.Height)) : 1f;
            int w = Math.Max(8, (int)(src.Width * k)), h = Math.Max(8, (int)(src.Height * k));
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            return b;
        }

        static string Recognize(Bitmap img)
        {
            using (img)
            {
                int w = img.Width, h = img.Height;
                var bytes = new byte[w * h * 4];
                var data = img.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < h; y++)
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), bytes, y * w * 4, w * 4);
                }
                finally { img.UnlockBits(data); }
                for (int i = 3; i < bytes.Length; i += 4) bytes[i] = 255;   // opaque

                IntPtr buffer = IntPtr.Zero, bitmap = IntPtr.Zero, op = IntPtr.Zero, info = IntPtr.Zero, result = IntPtr.Zero, text = IntPtr.Zero;
                try
                {
                    Check(Method<FnFromBytes>(buffers, Slot_CreateFromByteArray)(buffers, (uint)bytes.Length, bytes, out buffer), "CreateFromByteArray");
                    Check(Method<FnCopyFromBuffer>(bitmaps, Slot_CreateCopyFromBuffer)(bitmaps, buffer, Bgra8, w, h, out bitmap), "CreateCopyFromBuffer");
                    Check(Method<FnInOut>(engine, Slot_RecognizeAsync)(engine, bitmap, out op), "RecognizeAsync");
                    Check(Marshal.QueryInterface(op, ref IID_IAsyncInfo, out info), "IAsyncInfo");
                    var status = Method<FnStatus>(info, Slot_AsyncStatus);
                    int st = 0;
                    var t0 = Environment.TickCount;
                    while (true)
                    {
                        Check(status(info, out st), "Status");
                        if (st != 0) break;                                   // 0 started, 1 completed, 2 canceled, 3 error
                        if (Environment.TickCount - t0 > 5000) throw new TimeoutException("OCR took too long");
                        Thread.Sleep(5);
                    }
                    if (st != 1) return null;
                    Check(Method<FnOut>(op, Slot_GetResults)(op, out result), "GetResults");
                    if (result == IntPtr.Zero) return "";
                    Check(Method<FnOut>(result, Slot_ResultText)(result, out text), "Text");
                    if (text == IntPtr.Zero) return "";
                    int len;
                    IntPtr raw = WindowsGetStringRawBuffer(text, out len);
                    return raw == IntPtr.Zero ? "" : Marshal.PtrToStringUni(raw, len);
                }
                finally
                {
                    if (text != IntPtr.Zero) WindowsDeleteString(text);
                    foreach (var p in new[] { result, info, op, bitmap, buffer }) if (p != IntPtr.Zero) Marshal.Release(p);
                }
            }
        }

        static readonly Regex NumRx = new Regex(@"-?\d[\d,.]*(?:[kKmMbB](?![a-zA-Z]))?", RegexOptions.Compiled);

        /// <summary>
        /// The first number in some OCR text, like "HP 1,250" or "Gold: 3.4K". With <paramref name="percent"/>,
        /// "45/150" gives 30 (the first number as a percent of the second). False if there's no number.
        /// </summary>
        public static bool ParseNumber(string text, bool percent, out double value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;
            // common OCR mix-ups inside numbers: O for 0, l or I for 1, S for 5
            string t = Regex.Replace(text, @"(?<=\d)[oO]|[oO](?=\d)", "0");
            t = Regex.Replace(t, @"(?<=\d)[lI|]|[lI|](?=\d)", "1");
            t = Regex.Replace(t, @"(?<=\d)S(?=\d)", "5");
            if (percent)
            {
                var m = Regex.Match(t, @"(-?\d[\d,.]*)\s*[/\\]\s*(\d[\d,.]*)");
                double a, b;
                if (m.Success && ToNumber(m.Groups[1].Value, out a) && ToNumber(m.Groups[2].Value, out b) && b != 0)
                {
                    value = Math.Round(a * 100.0 / b, 2);
                    return true;
                }
                var p = Regex.Match(t, @"(-?\d[\d,.]*)\s*%");
                if (p.Success && ToNumber(p.Groups[1].Value, out a)) { value = a; return true; }
            }
            var n = NumRx.Match(t);
            return n.Success && ToNumber(n.Value, out value);
        }

        static bool ToNumber(string s, out double v)
        {
            v = 0;
            s = s.Replace(" ", "").Trim();
            double mul = 1;
            char last = s.Length > 0 ? char.ToLowerInvariant(s[s.Length - 1]) : ' ';
            if (last == 'k') mul = 1e3; else if (last == 'm') mul = 1e6; else if (last == 'b') mul = 1e9;
            if (mul != 1) s = s.Substring(0, s.Length - 1);
            s = s.TrimEnd('.', ',');
            // "1,250" and "1.250" are thousands; "3.4" and "3,4" are decimals
            if (Regex.IsMatch(s, @"^-?\d{1,3}([,.]\d{3})+$") && mul == 1) s = s.Replace(",", "").Replace(".", "");
            else
            {
                int lastSep = Math.Max(s.LastIndexOf(','), s.LastIndexOf('.'));
                if (lastSep >= 0) s = s.Substring(0, lastSep).Replace(",", "").Replace(".", "") + "." + s.Substring(lastSep + 1);
            }
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
            v *= mul;
            return true;
        }
    }
}
