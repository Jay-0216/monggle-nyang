using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace MonggleNyang
{
    /// <summary>픽셀 그림을 화면에 그리는 도우미와 귀여운 도트 글꼴(갈무리).</summary>
    public static class Pixel
    {
        static PrivateFontCollection fonts;
        static FontFamily family;

        public static FontFamily Family
        {
            get
            {
                if (family != null) return family;
                try
                {
                    var asm = typeof(Pixel).Assembly;
                    using (var s = asm.GetManifestResourceStream("MonggleNyang.Assets.Galmuri11-Bold.ttf"))
                    {
                        var data = new byte[s.Length];
                        s.Read(data, 0, data.Length);
                        fonts = new PrivateFontCollection();
                        if (Type.GetType("Mono.Runtime") != null)
                        {
                            // 미리보기 도구(리눅스 mono)용: 파일로 불러와요
                            string path = Path.Combine(Path.GetTempPath(), "MonggleNyang-Galmuri11-Bold.ttf");
                            File.WriteAllBytes(path, data);
                            fonts.AddFontFile(path);
                        }
                        else
                        {
                            var ptr = Marshal.AllocCoTaskMem(data.Length);
                            Marshal.Copy(data, 0, ptr, data.Length);
                            // AddMemoryFont는 메모리를 계속 참조하므로 해제하지 않아요.
                            fonts.AddMemoryFont(ptr, data.Length);
                        }
                        family = fonts.Families[0];
                    }
                }
                catch
                {
                    family = new FontFamily("Malgun Gothic");
                }
                return family;
            }
        }

        /// <summary>도트 글꼴. px는 글자 높이(픽셀). 11의 배수일 때 가장 또렷해요.</summary>
        public static Font Font(float px)
        {
            var fam = Family;
            var style = fam.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
            return new Font(fam, px, style, GraphicsUnit.Pixel);
        }

        public static void Crisp(Graphics g)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        }

        /// <summary>32x32 ARGB 배열을 비트맵에 복사해요.</summary>
        public static void Blit(uint[] px, Bitmap bmp)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                var ints = new int[px.Length];
                Buffer.BlockCopy(px, 0, ints, 0, px.Length * 4);
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(ints, y * bmp.Width, data.Scan0 + y * data.Stride, bmp.Width);
            }
            finally { bmp.UnlockBits(data); }
        }

        static readonly uint[] tmp = new uint[Renderer.W * Renderer.H];
        static Bitmap tmpBmp;

        /// <summary>펫 한 마리를 원하는 크기로 그려요.</summary>
        public static void DrawPet(Graphics g, Look look, Frame f, bool left, int x, int y, int scale)
        {
            if (tmpBmp == null) tmpBmp = new Bitmap(Renderer.W, Renderer.H, PixelFormat.Format32bppArgb);
            Renderer.Render(tmp, look, f, left);
            Blit(tmp, tmpBmp);
            var oldI = g.InterpolationMode; var oldP = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(tmpBmp, new Rectangle(x, y, Renderer.W * scale, Renderer.H * scale));
            g.InterpolationMode = oldI; g.PixelOffsetMode = oldP;
        }

        /// <summary>문자열 도트 스프라이트("RR.R" 등)를 그려요.</summary>
        public static void DrawSprite(Graphics g, string[] rows, int x, int y, int scale, Func<char, uint> color)
        {
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    uint col = color(rows[r][c]);
                    if (col == 0) continue;
                    using (var b = new SolidBrush(Color.FromArgb((int)col)))
                        g.FillRectangle(b, x + c * scale, y + r * scale, scale, scale);
                }
        }

        /// <summary>모서리가 계단처럼 깎인 도트 상자.</summary>
        public static void Box(Graphics g, Rectangle r, Color fill, Color border, int px = 2)
        {
            using (var b = new SolidBrush(border))
            {
                g.FillRectangle(b, r.X + px, r.Y, r.Width - 2 * px, r.Height);
                g.FillRectangle(b, r.X, r.Y + px, r.Width, r.Height - 2 * px);
            }
            using (var b = new SolidBrush(fill))
            {
                g.FillRectangle(b, r.X + 2 * px, r.Y + px, r.Width - 4 * px, r.Height - 2 * px);
                g.FillRectangle(b, r.X + px, r.Y + 2 * px, r.Width - 2 * px, r.Height - 4 * px);
            }
        }

        public static Icon MakeIcon(Look look)
        {
            using (var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    // 머리 부분만 크게
                    var px = new uint[Renderer.W * Renderer.H];
                    Renderer.Render(px, look, Frame.Of(Pose.Stand), false);
                    using (var full = new Bitmap(Renderer.W, Renderer.H, PixelFormat.Format32bppArgb))
                    {
                        Blit(px, full);
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(full, new Rectangle(0, 0, 32, 32), new Rectangle(12, 3, 19, 19), GraphicsUnit.Pixel);
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
