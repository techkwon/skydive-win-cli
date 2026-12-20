using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace SkydiveWinCli
{
    /// <summary>Skydive 덧씌움 창 하나를 찍은 그림(밝은 점 여부만 남김).</summary>
    internal sealed class Shot
    {
        public IntPtr Handle;
        public int Width, Height;
        public bool[] Bright; // Width*Height
        public byte[] Gray;   // Width*Height, 밝기(0~255). 글자 인식에는 가장자리 농도가 살아 있는 이 값을 쓴다.

        public bool SameAs(Shot other)
        {
            if (other == null || other.Width != Width || other.Height != Height) return false;
            for (int i = 0; i < Bright.Length; i++) if (Bright[i] != other.Bright[i]) return false;
            return true;
        }
    }

    internal sealed class Block { public int Top, Bottom, Left, Right; }

    /// <summary>
    /// Skydive는 답을 접근성 정보가 없는 덧씌움 창(OpenAI.Skydive.Overlay)에 말풍선으로 그린다.
    /// 그 창만 PrintWindow로 찍으면 검은 바탕에 흰 글씨만 남으므로, 보내기 전 그림과 비교해
    /// 새로 생긴 글 덩어리만 윈도우 내장 글자 인식으로 읽는다.
    /// </summary>
    internal static class Overlay
    {
        const string OverlayClass = "OpenAI.Skydive.Overlay";
        const int BrightThreshold = 110;

        public static List<Shot> Capture(ICollection<int> pids)
        {
            var shots = new List<Shot>();
            foreach (var w in Native.WindowsOf(pids))
            {
                // 화면 전체를 덮는 덧씌움 창만 본다(알약 둘레 빛·커서 같은 작은 창은 뺀다).
                if (!w.Visible || w.Class != OverlayClass || w.Width < 600 || w.Height < 400) continue;
                var shot = CaptureWindow(w);
                if (shot != null) shots.Add(shot);
            }
            return shots;
        }

        static Shot CaptureWindow(Native.Win w)
        {
            using (var bmp = new Bitmap(w.Width, w.Height, PixelFormat.Format32bppArgb))
            {
                bool ok;
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try { ok = Native.PrintWindow(w.Handle, hdc, 2 /* PW_RENDERFULLCONTENT */); }
                    finally { g.ReleaseHdc(hdc); }
                }
                if (!ok) return null;
                var shot = FromBitmap(bmp);
                shot.Handle = w.Handle;
                return shot;
            }
        }

        public static Shot FromBitmap(Bitmap bmp)
        {
            {
                var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int stride = data.Stride;
                    byte[] raw = new byte[stride * bmp.Height];
                    Marshal.Copy(data.Scan0, raw, 0, raw.Length);
                    var bright = new bool[bmp.Width * bmp.Height];
                    var gray = new byte[bmp.Width * bmp.Height];
                    for (int y = 0; y < bmp.Height; y++)
                    {
                        int row = y * stride;
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            int i = row + x * 4;
                            byte min = Math.Min(raw[i], Math.Min(raw[i + 1], raw[i + 2]));
                            gray[y * bmp.Width + x] = min;
                            bright[y * bmp.Width + x] = min > BrightThreshold;
                        }
                    }
                    return new Shot { Width = bmp.Width, Height = bmp.Height, Bright = bright, Gray = gray };
                }
                finally { bmp.UnlockBits(data); }
            }
        }

        /// <summary>
        /// 글 덩어리(말풍선 하나쯤)로 나눈다. 예전 답 말풍선이 화면 다른 자리에 남아 새 답과 나란히 있을 수 있어서,
        /// 세로 틈으로 나눈 뒤 가로 틈으로도 나누고, 나뉜 조각은 다시 세로로 나눈다.
        /// </summary>
        public static List<Block> FindBlocks(Shot s)
        {
            var blocks = new List<Block>();
            Split(s, new Block { Top = 0, Bottom = s.Height - 1, Left = 0, Right = s.Width - 1 }, 0, blocks);
            // 글자로 보기엔 너무 작은 덩어리(점, 커서 조각)는 버린다.
            return blocks.Where(b => b.Bottom - b.Top >= 8 && b.Right - b.Left >= 8)
                         .OrderBy(b => b.Top).ThenBy(b => b.Left).ToList();
        }

        static void Split(Shot s, Block region, int depth, List<Block> output)
        {
            int gapY = Math.Max(26, s.Height / 60), gapX = Math.Max(80, s.Width / 30);
            var bands = new List<Block>();
            Block cur = null; int last = -1;
            for (int y = region.Top; y <= region.Bottom; y++)
            {
                int l = -1, r = -1, row = y * s.Width;
                for (int x = region.Left; x <= region.Right; x++) if (s.Bright[row + x]) { if (l < 0) l = x; r = x; }
                if (l < 0) continue;
                if (cur == null || y - last > gapY) { cur = new Block { Top = y, Bottom = y, Left = l, Right = r }; bands.Add(cur); }
                else { cur.Bottom = y; if (l < cur.Left) cur.Left = l; if (r > cur.Right) cur.Right = r; }
                last = y;
            }
            foreach (Block band in bands)
            {
                var pieces = new List<Block>();
                Block piece = null; int lastX = -1;
                for (int x = band.Left; x <= band.Right; x++)
                {
                    bool any = false;
                    for (int y = band.Top; y <= band.Bottom && !any; y++) any = s.Bright[y * s.Width + x];
                    if (!any) continue;
                    if (piece == null || x - lastX > gapX) { piece = new Block { Top = band.Top, Bottom = band.Bottom, Left = x, Right = x }; pieces.Add(piece); }
                    else piece.Right = x;
                    lastX = x;
                }
                if (pieces.Count <= 1 && bands.Count == 1 || depth >= 6) { output.AddRange(pieces.Count == 0 ? new List<Block> { band } : pieces); continue; }
                if (pieces.Count == 1) { output.Add(pieces[0]); continue; }
                foreach (Block p in pieces) Split(s, p, depth + 1, output);
            }
        }

        /// <summary>이 덩어리가 보내기 전 그림에도 같은 자리에 같은 모양으로 있었는지.</summary>
        public static bool ExistedBefore(Shot now, Shot before, Block b)
        {
            if (before == null || before.Width != now.Width || before.Height != now.Height) return false;
            int total = 0, same = 0, beforeCount = 0;
            for (int y = b.Top; y <= b.Bottom; y++)
            {
                int row = y * now.Width;
                for (int x = b.Left; x <= b.Right; x++)
                {
                    bool n = now.Bright[row + x], o = before.Bright[row + x];
                    if (n) total++;
                    if (o) beforeCount++;
                    if (n && o) same++;
                }
            }
            if (total == 0) return true;
            return same >= total * 0.97 && beforeCount <= total * 1.03;
        }

        /// <summary>글 덩어리 하나를 글자 인식해 줄 목록으로 돌려준다.</summary>
        public static List<string> Recognize(Shot s, Block b, OcrEngine engine, string dumpDir = null)
        {
            const int pad = 24;
            int w = b.Right - b.Left + 1, h = b.Bottom - b.Top + 1;
            int cw = w + 2 * pad, ch = h + 2 * pad;
            int max = (int)OcrEngine.MaxImageDimension;
            int scale = cw * 2 <= max && ch * 2 <= max ? 2 : 1;
            string forced = Environment.GetEnvironmentVariable("SKYDIVE_WIN_CLI_OCR_SCALE"); // 조사용
            if (forced != null && int.TryParse(forced, out int fs) && fs >= 1 && fs <= 4 && cw * fs <= max && ch * fs <= max) scale = fs;
            int ow = cw * scale, oh = ch * scale;

            // 흰 바탕에 검은 글씨로 뒤집되, 가장자리 농도는 그대로 둔다(두 값으로 자르면 가는 글자가 빠진다).
            byte[] px;
            using (var crop = new Bitmap(cw, ch, PixelFormat.Format32bppArgb))
            {
                var cd = crop.LockBits(new Rectangle(0, 0, cw, ch), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                byte[] cb = new byte[cd.Stride * ch];
                for (int i = 0; i < cb.Length; i++) cb[i] = 255;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        byte v = (byte)(255 - s.Gray[(b.Top + y) * s.Width + b.Left + x]);
                        int o = (y + pad) * cd.Stride + (x + pad) * 4;
                        cb[o] = v; cb[o + 1] = v; cb[o + 2] = v;
                    }
                }
                Marshal.Copy(cb, 0, cd.Scan0, cb.Length);
                crop.UnlockBits(cd);
                using (var big = new Bitmap(ow, oh, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(big))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        g.Clear(Color.White);
                        g.DrawImage(crop, new Rectangle(0, 0, ow, oh), new Rectangle(0, 0, cw, ch), GraphicsUnit.Pixel);
                    }
                    if (dumpDir != null)
                    {
                        try { big.Save(System.IO.Path.Combine(dumpDir, "block-" + DateTime.Now.ToString("HHmmss-fff") + "-" + b.Top + ".png"), ImageFormat.Png); }
                        catch (Exception) { /* 조사용 저장 실패는 무시 */ }
                    }
                    var bd = big.LockBits(new Rectangle(0, 0, ow, oh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    px = new byte[ow * oh * 4];
                    for (int y = 0; y < oh; y++) Marshal.Copy(bd.Scan0 + y * bd.Stride, px, y * ow * 4, ow * 4);
                    big.UnlockBits(bd);
                }
            }
            var lines = new List<string>();
            using (var writer = new DataWriter())
            {
                writer.WriteBytes(px);
                IBuffer buffer = writer.DetachBuffer();
                using (SoftwareBitmap sb = SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, ow, oh, BitmapAlphaMode.Ignore))
                {
                    OcrResult result = Wait(engine.RecognizeAsync(sb));
                    foreach (OcrLine line in result.Lines)
                    {
                        if (dumpDir != null) DumpWords(line, dumpDir);
                        string text = JoinWords(line);
                        if (text.Length > 0) lines.Add(text);
                    }
                }
            }
            return lines;
        }

        static void DumpWords(OcrLine line, string dumpDir)
        {
            var sb = new StringBuilder();
            OcrWord prev = null;
            foreach (OcrWord word in line.Words)
            {
                double gap = prev == null ? 0 : word.BoundingRect.X - (prev.BoundingRect.X + prev.BoundingRect.Width);
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "[{0}] x={1:F0} w={2:F0} h={3:F0} gap={4:F0}\n", word.Text, word.BoundingRect.X, word.BoundingRect.Width, word.BoundingRect.Height, gap);
                prev = word;
            }
            sb.Append("----\n");
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(dumpDir, "words.txt"), sb.ToString(), new UTF8Encoding(false)); }
            catch (Exception) { }
        }

        public static OcrEngine CreateEngine()
        {
            OcrEngine e = OcrEngine.TryCreateFromUserProfileLanguages();
            if (e != null) return e;
            foreach (var lang in OcrEngine.AvailableRecognizerLanguages)
            {
                e = OcrEngine.TryCreateFromLanguage(lang);
                if (e != null) return e;
            }
            return null;
        }

        public static string[] EngineLanguages()
        {
            try { return OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToArray(); }
            catch (Exception) { return new string[0]; }
        }

        /// <summary>
        /// 한글·한자는 글자 인식이 글자마다 낱말로 쪼개 돌려줄 때가 있다.
        /// 두 낱말 사이 틈이 글자 높이에 견줘 좁고 양쪽이 한글·한자면 붙여 쓴다.
        /// (재 본 값: 진짜 띄어쓰기는 높이의 0.42배 이상, 잘못 쪼개진 틈은 0.30배 이하)
        /// </summary>
        static string JoinWords(OcrLine line)
        {
            var sb = new StringBuilder();
            OcrWord prev = null;
            foreach (OcrWord word in line.Words)
            {
                if (prev != null)
                {
                    double gap = word.BoundingRect.X - (prev.BoundingRect.X + prev.BoundingRect.Width);
                    double height = Math.Max(prev.BoundingRect.Height, word.BoundingRect.Height);
                    bool cjk = prev.Text.Length > 0 && word.Text.Length > 0 && IsCjk(prev.Text[prev.Text.Length - 1]) && IsCjk(word.Text[0]);
                    if (!(cjk && gap < height * 0.36)) sb.Append(' ');
                }
                sb.Append(word.Text);
                prev = word;
            }
            return sb.ToString().Trim();
        }

        static bool IsCjk(char c)
        {
            return (c >= 0xAC00 && c <= 0xD7A3) || (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0x3040 && c <= 0x30FF) || (c >= 0x3131 && c <= 0x318E);
        }

        static T Wait<T>(IAsyncOperation<T> op)
        {
            var info = (IAsyncInfo)op;
            while (info.Status == AsyncStatus.Started) Thread.Sleep(10);
            if (info.Status == AsyncStatus.Error) throw info.ErrorCode ?? new InvalidOperationException("OCR failed");
            return op.GetResults();
        }
    }
}
