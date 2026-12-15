using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonggleNyang
{
    /// <summary>
    /// 돌보기 창: 내 펫 / 옷장 / 도감 / 친구 펫 / 설정.
    /// 창 테두리부터 버튼까지 전부 직접 그린 파스텔 도트 스타일이에요 (작은 도트 화면을 Z배 확대).
    /// </summary>
    public sealed class CareForm : Form
    {
        const int LW = 440, LH = 340;           // 논리 크기 (도트 단위)
        const int TOP = 82, BOTTOM = 314;       // 내용 영역

        // ---- 파스텔 팔레트 ----
        static readonly Color Bg = Color.FromArgb(255, 247, 250);
        static readonly Color Dot = Color.FromArgb(255, 232, 240);
        static readonly Color Ink = Color.FromArgb(110, 68, 96);
        static readonly Color Ink2 = Color.FromArgb(184, 140, 166);
        static readonly Color FrameC = Color.FromArgb(122, 78, 110);
        static readonly Color Head = Color.FromArgb(255, 183, 206);
        static readonly Color HeadD = Color.FromArgb(246, 150, 184);
        static readonly Color Soft = Color.FromArgb(240, 190, 210);      // 카드 테두리
        static readonly Color SoftShadow = Color.FromArgb(250, 218, 230);
        static readonly Color Pink = Color.FromArgb(255, 170, 200);
        static readonly Color Mint = Color.FromArgb(168, 232, 205);
        static readonly Color Sky = Color.FromArgb(178, 222, 255);
        static readonly Color Lemon = Color.FromArgb(255, 232, 150);
        static readonly Color Lilac = Color.FromArgb(220, 204, 255);
        static readonly Color Peach = Color.FromArgb(255, 214, 180);
        static readonly Color Gray = Color.FromArgb(232, 226, 234);
        static readonly Color White = Color.White;

        sealed class Btn
        {
            public Rectangle R;
            public Action Click;
            public bool Enabled = true;
        }

        readonly GameState game;
        readonly int Z;
        readonly Font font;
        readonly List<Btn> btns = new List<Btn>();
        Point mouse = new Point(-1, -1);
        bool mouseDown;
        int tab, shopFilter;
        readonly int[] scroll = new int[5];
        int contentH;
        int anim;
        readonly Timer timer = new Timer { Interval = 160 };
        string status = "", hint = "";
        DateTime statusUntil;

        // 친구 펫
        static List<FriendPet> gallery;
        bool loading, busy;
        string overlay;                 // null, "device", "token", "shared"
        GitHub.DeviceCode device;
        bool cancelLogin;
        string sharedUrl = "";

        readonly TextBox nameBox, msgBox, tokenBox;
        Rectangle msgRect = Rectangle.Empty, nameRect = Rectangle.Empty, tokenRect = Rectangle.Empty;

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        public CareForm(GameState game, int startTab)
        {
            this.game = game;
            tab = startTab;
            float dpi;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            Z = Math.Max(2, (int)Math.Floor(2 * dpi + 0.25));
            var wa = Screen.PrimaryScreen.WorkingArea;
            while (Z > 1 && (LW * Z > wa.Width || LH * Z > wa.Height - 20)) Z--;

            Text = "몽글냥 - " + game.PetName;
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(LW * Z, LH * Z);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = true;
            try { Icon = Pixel.MakeIcon(game.Look); } catch { }
            Region = StepRegion(ClientSize.Width, ClientSize.Height, Z);

            font = Pixel.Font(11);

            var boxFont = new Font("Malgun Gothic", 8.5f * Z / 2f);
            nameBox = MakeBox(boxFont, 10, false);
            msgBox = MakeBox(boxFont, 30, false);
            tokenBox = MakeBox(boxFont, 200, true);
            nameBox.Text = game.PetName;
            msgBox.Text = "우리 " + game.PetName + " 귀엽죠?";

            timer.Tick += (s, e) => { anim++; Invalidate(); };
            timer.Start();
            game.Changed += OnGame;
            if (tab == 3 && gallery == null) LoadGallery();
        }

        TextBox MakeBox(Font f, int max, bool secret)
        {
            var t = new TextBox
            {
                Font = f, MaxLength = max, BorderStyle = BorderStyle.None, Visible = false,
                BackColor = White, ForeColor = Ink, UseSystemPasswordChar = secret,
            };
            Controls.Add(t);
            return t;
        }

        /// <summary>창 모서리를 계단처럼 둥글게 깎아요.</summary>
        static Region StepRegion(int w, int h, int z)
        {
            var path = new GraphicsPath();
            path.AddRectangle(new Rectangle(3 * z, 0, w - 6 * z, h));
            path.AddRectangle(new Rectangle(0, 3 * z, w, h - 6 * z));
            path.AddRectangle(new Rectangle(z, z, w - 2 * z, h - 2 * z));
            var r = new Region(new Rectangle(0, 0, 0, 0));
            r.Union(new Rectangle(3 * z, 0, w - 6 * z, h));
            r.Union(new Rectangle(0, 3 * z, w, h - 6 * z));
            r.Union(new Rectangle(z, z, w - 2 * z, h - 2 * z));
            return r;
        }

        void OnGame()
        {
            if (!IsDisposed) Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            cancelLogin = true;
            timer.Stop();
            game.Changed -= OnGame;
            game.SaveIfDirty();
            base.OnFormClosed(e);
        }

        public void ShowTab(int t)
        {
            tab = t;
            overlay = null;
            if (tab == 3 && gallery == null) LoadGallery();
            Invalidate();
        }

        void Status(string s, int seconds = 4)
        {
            status = s;
            statusUntil = DateTime.Now.AddSeconds(seconds);
            Invalidate();
        }

        // ================= 입력 =================
        Point L(Point p) { return new Point(p.X / Z, p.Y / Z); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = L(e.Location);
            var b = HitBtn(mouse);
            Cursor = b != null && b.Enabled && b.Click != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            mouse = new Point(-1, -1);
            Invalidate();
        }

        Btn HitBtn(Point p)
        {
            for (int i = btns.Count - 1; i >= 0; i--)
                if (btns[i].R.Contains(p)) return btns[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var p = L(e.Location);
            mouseDown = true;
            Invalidate();
            // 위쪽 분홍 띠를 잡으면 창을 옮겨요
            if (e.Button == MouseButtons.Left && p.Y < 46 && HitBtn(p) == null && overlay == null)
            {
                mouseDown = false;
                ReleaseCapture();
                SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            mouseDown = false;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            var b = HitBtn(L(e.Location));
            if (b != null && b.Enabled && b.Click != null)
            {
                Sound.Play("click");
                b.Click();
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (overlay != null) return;
            int view = BOTTOM - TOP;
            scroll[tab] = Math.Max(0, Math.Min(Math.Max(0, contentH - view), scroll[tab] - Math.Sign(e.Delta) * 40));
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { if (overlay != null) { overlay = null; cancelLogin = true; Invalidate(); } else Close(); }
        }

        // ================= 작은 도트 아이콘 =================
        static readonly string[] IcoHeart = { ".RR.RR.", "RRRRRRR", "RRRRRRR", ".RRRRR.", "..RRR..", "...R..." };
        static readonly string[] IcoFish = { "..OOO..O", ".OOOOOOO", "OKOOOOO.", ".OOOOOOO", "..OOO..O" };
        static readonly string[] IcoDrop = { "..B..", ".BBB.", ".BBB.", "BBwBB", "BwBBB", "BBBBB", ".BBB." };
        static readonly string[] IcoBolt = { "...YY", "..YY.", ".YYYY", "YYYY.", "..YY.", ".YY..", "YY..." };
        static readonly string[] IcoSmile = { ".PPPPP.", "PPPPPPP", "PKPPPKP", "PPPPPPP", "PKPPPKP", ".PKKKP.", "..PPP.." };
        static readonly string[] IcoRibbon = { "RR...RR", "RRR.RRR", "RRRrRRR", "RRR.RRR", "RR...RR" };
        static readonly string[] IcoStar = { "...Y...", "..YYY..", "YYYYYYY", ".YYYYY.", "..YYY..", ".YY.YY.", "YY...YY" };
        static readonly string[] IcoPaw = { ".P.P.P.", ".P.P.P.", ".......", "..PPP..", ".PPPPP.", ".PPPPP.", "..PPP.." };
        static readonly string[] IcoGear = { "...G...", ".GGGGG.", ".GG.GG.", "GG...GG", ".GG.GG.", ".GGGGG.", "...G..." };
        static readonly string[] IcoYarn = { ".PPP.", "PPpPP", "PpPPP", "PPPpP", ".PPP." };
        static readonly string[] IcoMoon = { "..YYY", ".YY..", "YY...", "YY...", "YY...", ".YY..", "..YYY" };
        static readonly string[] IcoSoap = { ".B.B.", "B.B.B", ".BBB.", "BwBBB", "BBBBB", ".BBB." };
        static readonly string[] IcoClose = { "K...K", ".K.K.", "..K..", ".K.K.", "K...K" };
        static readonly string[] IcoMin = { ".....", ".....", ".....", "KKKKK", "....." };

        static uint IconColor(char c)
        {
            switch (c)
            {
                case 'R': return 0xFFFF6B95u;
                case 'r': return 0xFFD04070u;
                case 'O': return 0xFFFFA25Cu;
                case 'K': return 0xFF6E4460u;
                case 'B': return 0xFF7EC4FFu;
                case 'w': return 0xFFFFFFFFu;
                case 'Y': return 0xFFFFC93Cu;
                case 'P': return 0xFFFF9EC4u;
                case 'p': return 0xFFE0609Au;
                case 'G': return 0xFFA894C4u;
                default: return 0;
            }
        }

        void Icon1(string[] ico, int x, int y, int scale = 1)
        {
            Pixel.DrawSprite(G, ico, x, y, scale, IconColor);
        }

        // ================= 그리기 도우미 =================
        Graphics G;

        void Text1(string s, int x, int y, Color c, Font f = null)
        {
            using (var b = new SolidBrush(c)) G.DrawString(s, f ?? font, b, x, y, StringFormat.GenericTypographic);
        }

        /// <summary>하얀 테두리를 두른 글자 (제목용).</summary>
        void TextOutlined(string s, int x, int y, Color c, Color outline)
        {
            using (var b = new SolidBrush(outline))
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (dx != 0 || dy != 0) G.DrawString(s, font, b, x + dx, y + dy, StringFormat.GenericTypographic);
            Text1(s, x, y, c);
        }

        int TextW(string s, Font f = null)
        {
            return (int)Math.Ceiling(G.MeasureString(s, f ?? font, 2000, StringFormat.GenericTypographic).Width);
        }

        void TextC(string s, Rectangle r, Color c)
        {
            int w = TextW(s);
            Text1(s, r.X + (r.Width - w) / 2, r.Y + (r.Height - 11) / 2 - 1, c);
        }

        string Fit(string s, int width)
        {
            if (TextW(s) <= width) return s;
            while (s.Length > 1 && TextW(s + "..") > width) s = s.Substring(0, s.Length - 1);
            return s + "..";
        }

        static Color Shade(Color c, int k = 30)
        {
            return Color.FromArgb(Math.Max(0, c.R - k), Math.Max(0, c.G - k - 8), Math.Max(0, c.B - k + 6 < 0 ? 0 : c.B - k + 6));
        }

        static Color Light(Color c, int k = 40)
        {
            return Color.FromArgb(Math.Min(255, c.R + k), Math.Min(255, c.G + k), Math.Min(255, c.B + k));
        }

        void Fill(Color c, int x, int y, int w, int h)
        {
            using (var b = new SolidBrush(c)) G.FillRectangle(b, x, y, w, h);
        }

        /// <summary>모서리가 한 칸 깎인 사각형.</summary>
        void RoundFill(Color c, Rectangle r, int cut = 1)
        {
            Fill(c, r.X + cut, r.Y, r.Width - 2 * cut, r.Height);
            Fill(c, r.X, r.Y + cut, r.Width, r.Height - 2 * cut);
            if (cut >= 2) Fill(c, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
        }

        /// <summary>테두리 + 속 + 아래 그림자가 있는 귀여운 카드.</summary>
        void Card(Rectangle r, Color fill, Color? border = null)
        {
            RoundFill(SoftShadow, new Rectangle(r.X, r.Y + 2, r.Width, r.Height), 2);
            RoundFill(border ?? Soft, r, 2);
            RoundFill(fill, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 2);
        }

        Btn Button(Rectangle r, string text, Color fill, Action click, bool enabled = true, string hintText = null, string[] icon = null)
        {
            bool hover = enabled && click != null && r.Contains(mouse);
            bool press = hover && mouseDown;
            var body = !enabled ? Gray : hover ? Light(fill, 14) : fill;
            int lift = press ? 0 : 2;
            // 아래 두께 (입체 느낌)
            RoundFill(enabled ? Shade(fill, 40) : Shade(Gray, 20), new Rectangle(r.X, r.Y + 2, r.Width, r.Height - 2), 2);
            var top = new Rectangle(r.X, r.Y + (2 - lift), r.Width, r.Height - 2);
            RoundFill(enabled ? FrameC : Ink2, top, 2);
            RoundFill(body, new Rectangle(top.X + 1, top.Y + 1, top.Width - 2, top.Height - 2), 2);
            Fill(Color.FromArgb(150, 255, 255, 255), top.X + 3, top.Y + 2, Math.Max(0, top.Width - 6), 1);
            int tw = TextW(text) + (icon != null ? 10 : 0);
            int tx = top.X + (top.Width - tw) / 2;
            if (icon != null)
            {
                int iw = 0; foreach (var row in icon) iw = Math.Max(iw, row.Length);
                Icon1(icon, tx + (8 - iw) / 2, top.Y + (top.Height - icon.Length) / 2);
                tx += 10;
            }
            Text1(text, tx, top.Y + (top.Height - 11) / 2 - 1, enabled ? Ink : Ink2);
            var btn = new Btn { R = r, Click = click, Enabled = enabled };
            btns.Add(btn);
            if (r.Contains(mouse) && hintText != null) hint = hintText;
            return btn;
        }

        /// <summary>켜짐/꺼짐 스위치.</summary>
        void Toggle(Rectangle r, bool on, Action click, string hintText = null)
        {
            RoundFill(FrameC, r, 2);
            RoundFill(on ? Mint : Gray, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 2);
            int kw = r.Height - 4;
            var knob = new Rectangle(on ? r.Right - kw - 2 : r.X + 2, r.Y + 2, kw, kw);
            RoundFill(FrameC, knob, 2);
            RoundFill(White, new Rectangle(knob.X + 1, knob.Y + 1, knob.Width - 2, knob.Height - 2), 1);
            Text1(on ? "켜짐" : "꺼짐", r.Right + 6, r.Y + (r.Height - 11) / 2 - 1, on ? Ink : Ink2);
            btns.Add(new Btn { R = new Rectangle(r.X, r.Y, r.Width + 36, r.Height), Click = click });
            if (r.Contains(mouse) && hintText != null) hint = hintText;
        }

        void Coin(int x, int y)
        {
            Pixel.DrawSprite(G, Renderer.Coin, x, y, 2, Renderer.EffectColor);
        }

        /// <summary>코인 아이콘 + 가격이 들어간 버튼.</summary>
        Btn PriceButton(Rectangle r, int price, Action click, bool enabled, string hintText)
        {
            var b = Button(r, "     " + price, Lemon, click, enabled, hintText);
            int w = TextW("     " + price);
            bool press = enabled && r.Contains(mouse) && mouseDown;
            Coin(r.X + (r.Width - w) / 2 - 1, r.Y + (press ? 6 : 4) + (r.Height - 14) / 2 - 1);
            return b;
        }

        void Section(string title, string[] icon, int x, int y)
        {
            Icon1(icon, x, y + 2);
            Text1(title, x + 11, y, Ink);
        }

        // ================= 그리기 =================
        protected override void OnPaint(PaintEventArgs e)
        {
            G = e.Graphics;
            Pixel.Crisp(G);
            G.ScaleTransform(Z, Z);
            btns.Clear();
            hint = "";
            bool hasOverlay = overlay != null;
            var saveMouse = mouse;
            if (hasOverlay) mouse = new Point(-1, -1);

            DrawBackground();
            var clip = new Rectangle(4, TOP, LW - 8, BOTTOM - TOP);
            var state = G.Save();
            G.SetClip(clip);
            int before = btns.Count;
            int y0 = TOP + 6 - scroll[tab];
            int end = y0;
            switch (tab)
            {
                case 0: end = DrawPet(y0); break;
                case 1: end = DrawShop(y0); break;
                case 2: end = DrawDex(y0); break;
                case 3: end = DrawFriends(y0); break;
                case 4: end = DrawSettings(y0); break;
            }
            contentH = end - y0 + 10;
            G.Restore(state);
            for (int i = btns.Count - 1; i >= before; i--)
            {
                var r = Rectangle.Intersect(btns[i].R, clip);
                if (r.Height < 6) btns.RemoveAt(i); else btns[i].R = r;
            }
            DrawHeader();
            DrawTabs();
            DrawScrollbar();
            DrawStatusBar();
            DrawFrame();
            PlaceBoxes();

            mouse = saveMouse;
            if (hasOverlay)
            {
                btns.Clear();
                DrawOverlay();
                PlaceBoxes();
            }
        }

        void DrawBackground()
        {
            Fill(Bg, 0, 0, LW, LH);
            // 물방울 무늬
            for (int y = 50; y < LH; y += 16)
                for (int x = ((y / 16) % 2) * 8; x < LW; x += 16)
                    Fill(Dot, x + 4, y + 4, 2, 2);
        }

        void DrawFrame()
        {
            // 창 테두리 (계단 모서리)
            Fill(FrameC, 3, 0, LW - 6, 1); Fill(FrameC, 3, LH - 1, LW - 6, 1);
            Fill(FrameC, 0, 3, 1, LH - 6); Fill(FrameC, LW - 1, 3, 1, LH - 6);
            Fill(FrameC, 1, 1, 2, 1); Fill(FrameC, 1, 2, 1, 1);
            Fill(FrameC, LW - 3, 1, 2, 1); Fill(FrameC, LW - 2, 2, 1, 1);
            Fill(FrameC, 1, LH - 2, 2, 1); Fill(FrameC, 1, LH - 3, 1, 1);
            Fill(FrameC, LW - 3, LH - 2, 2, 1); Fill(FrameC, LW - 2, LH - 3, 1, 1);
        }

        void DrawHeader()
        {
            Fill(Head, 1, 1, LW - 2, 40);
            // 분홍 띠의 물방울
            for (int x = 6; x < LW; x += 22) Fill(Light(Head, 20), x + ((x / 22) % 2) * 6, 8 + ((x / 22) % 3) * 9, 3, 3);
            // 아래쪽 물결 (스캘럽)
            for (int x = 1; x < LW - 1; x += 12)
            {
                Fill(Head, x + 2, 41, 8, 2);
                Fill(Head, x + 4, 43, 4, 1);
                Fill(HeadD, x, 41, 2, 1);
            }
            // 마스코트 (머리만 빼꼼)
            var f = MonggleNyang.Frame.Of(Pose.Stand, anim % 30 == 0 ? Eyes.Closed : Eyes.Happy);
            var st = G.Save();
            G.SetClip(new Rectangle(6, 2, 40, 40));
            Pixel.DrawPet(G, game.Look, f, false, -18, -4, 2);
            G.Restore(st);
            TextOutlined("몽글냥", 50, 7, FrameC, White);
            Icon1(IcoHeart, 50 + TextW("몽글냥") + 6, 9 + (anim / 4) % 2);
            Text1(game.PetName + "와 함께 " + (int)(game.CareMinutes / 60) + "시간째", 50, 23, White);

            // 코인
            string c = game.Coins.ToString("N0");
            int w = TextW(c) + 28;
            var r = new Rectangle(LW - w - 52, 12, w, 20);
            RoundFill(Shade(Lemon, 50), new Rectangle(r.X, r.Y + 2, r.Width, r.Height), 2);
            RoundFill(FrameC, r, 2);
            RoundFill(Lemon, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 2);
            Fill(Color.FromArgb(160, 255, 255, 255), r.X + 4, r.Y + 2, r.Width - 8, 1);
            Coin(r.X + 5, r.Y + 5);
            Text1(c, r.X + 20, r.Y + 4, Ink);

            // 최소화 / 닫기
            SmallBtn(new Rectangle(LW - 46, 12, 18, 18), IcoMin, Lilac, () => WindowState = FormWindowState.Minimized);
            SmallBtn(new Rectangle(LW - 25, 12, 18, 18), IcoClose, Pink, Close);
        }

        void SmallBtn(Rectangle r, string[] ico, Color c, Action click)
        {
            bool hover = r.Contains(mouse);
            RoundFill(Shade(c, 40), new Rectangle(r.X, r.Y + 2, r.Width, r.Height), 2);
            var top = new Rectangle(r.X, r.Y + (hover && mouseDown ? 2 : 0), r.Width, r.Height);
            RoundFill(FrameC, top, 2);
            RoundFill(hover ? Light(c, 20) : c, new Rectangle(top.X + 1, top.Y + 1, top.Width - 2, top.Height - 2), 2);
            Icon1(ico, top.X + 6, top.Y + 6);
            btns.Add(new Btn { R = r, Click = click });
        }

        void DrawTabs()
        {
            Fill(Bg, 1, 44, LW - 2, TOP - 44);
            string[] names = { "내 펫", "옷장", "도감", "친구 펫", "설정" };
            string[][] icons = { IcoHeart, IcoRibbon, IcoStar, IcoPaw, IcoGear };
            Color[] colors = { Pink, Lilac, Lemon, Mint, Sky };
            int x = 8, w = 80;
            for (int i = 0; i < names.Length; i++)
            {
                bool on = i == tab;
                bool hover = !on && new Rectangle(x, 50, w, 26).Contains(mouse);
                int y = on ? 49 : hover ? 51 : 53;
                var r = new Rectangle(x, y, w, TOP - 2 - y);
                if (on) RoundFill(Shade(colors[i], 40), new Rectangle(r.X, r.Y + 2, r.Width, r.Height - 2), 2);
                RoundFill(on ? FrameC : Soft, r, 2);
                RoundFill(on ? colors[i] : Light(colors[i], 30), new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 2);
                if (on) Fill(Color.FromArgb(150, 255, 255, 255), r.X + 3, r.Y + 2, r.Width - 6, 1);
                int tw = TextW(names[i]) + 11;
                Icon1(icons[i], r.X + (w - tw) / 2, r.Y + (on ? 8 : 7));
                Text1(names[i], r.X + (w - tw) / 2 + 11, r.Y + 6, on ? Ink : Ink2);
                int idx = i;
                btns.Add(new Btn { R = new Rectangle(x, 49, w, TOP - 49), Click = () => ShowTab(idx) });
                x += w + 5;
            }
            Fill(FrameC, 1, TOP - 2, LW - 2, 1);
            Fill(Soft, 1, TOP - 1, LW - 2, 1);
        }

        void DrawScrollbar()
        {
            int view = BOTTOM - TOP;
            if (contentH <= view) { scroll[tab] = 0; return; }
            scroll[tab] = Math.Min(scroll[tab], contentH - view);
            int h = Math.Max(20, view * view / contentH);
            int y = TOP + (view - h) * scroll[tab] / (contentH - view);
            RoundFill(Dot, new Rectangle(LW - 8, TOP + 3, 5, view - 6), 1);
            RoundFill(Pink, new Rectangle(LW - 8, y + 3, 5, h - 6), 1);
        }

        void DrawStatusBar()
        {
            Fill(Bg, 1, BOTTOM, LW - 2, LH - BOTTOM - 1);
            Fill(Soft, 1, BOTTOM, LW - 2, 1);
            var r = new Rectangle(8, BOTTOM + 5, LW - 16, 18);
            RoundFill(Soft, r, 2);
            RoundFill(White, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 2);
            string s = hint != "" ? hint : (DateTime.Now < statusUntil || busy || loading ? status : Mood());
            Icon1(IcoPaw, r.X + 6, r.Y + 5);
            Text1(Fit(s, r.Width - 28), r.X + 18, r.Y + 3, Ink);
        }

        string Mood()
        {
            if (game.Asleep) return game.PetName + "는 쿨쿨 자는 중이에요. zZ";
            if (game.Hunger < 25) return game.PetName + "가 배고파해요. 밥을 주세요!";
            if (game.Fun < 25) return game.PetName + "가 심심해해요. 놀아 주세요!";
            if (game.Clean < 25) return game.PetName + "가 찝찝해해요. 씻겨 주세요!";
            if (game.Energy < 25) return game.PetName + "가 졸려해요. 재워 주세요!";
            if (game.Average >= 75) return game.PetName + "는 지금 아주 행복해요!";
            return game.PetName + "는 기분이 괜찮아요.";
        }

        // ---------------- 내 펫 ----------------
        int DrawPet(int y)
        {
            var room = new Rectangle(10, y, 160, 196);
            Card(room, White);
            var inner = new Rectangle(room.X + 3, room.Y + 3, room.Width - 6, room.Height - 34);
            // 벽지 (세로 줄무늬)
            Fill(Color.FromArgb(232, 248, 240), inner.X, inner.Y, inner.Width, inner.Height);
            for (int sx = inner.X + 4; sx < inner.Right; sx += 10) Fill(Color.FromArgb(214, 240, 228), sx, inner.Y, 4, inner.Height);
            // 창문 + 커튼
            var win = new Rectangle(inner.X + 92, inner.Y + 10, 44, 36);
            RoundFill(FrameC, win, 1);
            Fill(Sky, win.X + 2, win.Y + 2, win.Width - 4, win.Height - 4);
            Fill(White, win.X + 8, win.Y + 8, 8, 3); Fill(White, win.X + 6, win.Y + 11, 14, 3);  // 구름
            Fill(FrameC, win.X + win.Width / 2, win.Y, 1, win.Height);
            Fill(FrameC, win.X, win.Y + win.Height / 2, win.Width, 1);
            Fill(Pink, win.X - 4, win.Y - 2, 8, win.Height + 6); Fill(Shade(Pink), win.X - 1, win.Y - 2, 1, win.Height + 6);
            Fill(Pink, win.Right - 4, win.Y - 2, 8, win.Height + 6); Fill(Shade(Pink), win.Right, win.Y - 2, 1, win.Height + 6);
            Fill(FrameC, win.X - 6, win.Y - 4, win.Width + 12, 2);
            // 액자
            var pic = new Rectangle(inner.X + 14, inner.Y + 14, 24, 20);
            RoundFill(Peach, pic, 1);
            Fill(Lemon, pic.X + 2, pic.Y + 2, pic.Width - 4, pic.Height - 4);
            Icon1(IcoHeart, pic.X + 9 - 0, pic.Y + 7 + (anim / 4) % 2);
            // 바닥 + 러그
            int floorY = inner.Y + 112;
            Fill(Color.FromArgb(255, 222, 186), inner.X, floorY, inner.Width, inner.Bottom - floorY);
            for (int i = 0; floorY + 6 + i * 8 < inner.Bottom; i++) Fill(Color.FromArgb(244, 200, 160), inner.X, floorY + 6 + i * 8, inner.Width, 1);
            RoundFill(Color.FromArgb(255, 190, 214), new Rectangle(inner.X + 14, floorY + 22, inner.Width - 28, 14), 3);
            RoundFill(Color.FromArgb(255, 214, 230), new Rectangle(inner.X + 18, floorY + 25, inner.Width - 36, 8), 2);

            var f = MonggleNyang.Frame.Of(Pose.Sit);
            f.Tail = (anim / 3) % 2;
            if (game.Asleep) { f.Pose = Pose.Loaf; f.Eyes = Eyes.Closed; }
            else if (game.IsSad) { f.Eyes = Eyes.Sad; f.Ears = Ears.Down; }
            else if (game.Average >= 75) f.Eyes = (anim / 12) % 3 == 0 ? Eyes.Happy : Eyes.Open;
            if (!game.Asleep && anim % 22 == 0) f.Eyes = Eyes.Closed;
            var st = G.Save();
            G.SetClip(Rectangle.Intersect(inner, G.ClipBounds == RectangleF.Empty ? inner : Rectangle.Round(G.ClipBounds)));
            Pixel.DrawPet(G, game.Look, f, false, inner.X + 12, inner.Y + 32, 4);
            G.Restore(st);
            if (game.Asleep) Pixel.DrawSprite(G, Renderer.Zz, inner.X + 116, inner.Y + 64 - (anim % 8), 2, Renderer.EffectColor);

            // 이름표
            var tag = new Rectangle(room.X + 8, room.Bottom - 27, room.Width - 16, 20);
            RoundFill(Soft, tag, 2);
            RoundFill(Color.FromArgb(255, 240, 246), new Rectangle(tag.X + 1, tag.Y + 1, tag.Width - 2, tag.Height - 2), 2);
            Icon1(IcoHeart, tag.X + 5, tag.Y + 7);
            Text1(Fit(game.PetName, 60), tag.X + 15, tag.Y + 4, Ink);
            string sub = Catalog.GetBreed(game.Look.Breed).Name;
            Text1(sub, tag.Right - TextW(sub) - 6, tag.Y + 4, Ink2);

            // 수치 카드
            int x = 180, w = LW - x - 14;
            var statBox = new Rectangle(x, y, w, 100);
            Card(statBox, White);
            Bar(IcoFish, "포만감", game.Hunger, x + 8, y + 8, w - 16, Color.FromArgb(255, 176, 110));
            Bar(IcoSmile, "기분", game.Fun, x + 8, y + 31, w - 16, Color.FromArgb(255, 140, 180));
            Bar(IcoDrop, "청결", game.Clean, x + 8, y + 54, w - 16, Color.FromArgb(120, 196, 255));
            Bar(IcoBolt, "에너지", game.Energy, x + 8, y + 77, w - 16, Color.FromArgb(140, 214, 150));

            int by = y + 108;
            int bw = (w - 8) / 3;
            Section("밥 주기", IcoFish, x + 2, by);
            by += 15;
            Button(new Rectangle(x, by, bw, 24), "사료", Lemon, () => game.Feed("kibble"), true, "사료 (무료): 포만감 +25");
            PriceButton(new Rectangle(x + bw + 4, by, bw, 24), 5, () => game.Feed("fish"), game.Coins >= 5, "생선 (5코인): 포만감 +45, 기분 +5");
            PriceButton(new Rectangle(x + 2 * (bw + 4), by, bw, 24), 8, () => game.Feed("churu"), game.Coins >= 8, "츄르 (8코인): 포만감 +30, 기분 +20");
            Text1("생선", x + bw + 4 + bw - 26, by - 13, Ink2);
            Text1("츄르", x + 2 * (bw + 4) + bw - 26, by - 13, Ink2);
            by += 32;
            int hw = (w - 4) / 2;
            Section("놀아주기", IcoYarn, x + 2, by);
            Section("돌보기", IcoSoap, x + hw + 6, by);
            by += 15;
            Button(new Rectangle(x, by, (hw - 4) / 2, 24), "털실", Pink, () => game.Play("ball"), true, "털실 공: 기분 +15, 에너지 -5", IcoYarn);
            Button(new Rectangle(x + (hw - 4) / 2 + 4, by, (hw - 4) / 2, 24), "낚싯대", Pink, () => game.Play("rod"), true, "낚싯대: 기분 +22, 에너지 -8");
            Button(new Rectangle(x + hw + 4, by, (hw - 4) / 2, 24), "목욕", Sky, () => game.Bath(), true, "목욕: 청결 +45 (물은 조금 싫어해요)", IcoSoap);
            Button(new Rectangle(x + hw + 4 + (hw - 4) / 2 + 4, by, (hw - 4) / 2, 24), game.Asleep ? "깨우기" : "재우기", Lilac, () => game.ToggleSleep(), true,
                "자는 동안 에너지가 차고 다른 수치는 천천히 줄어요", IcoMoon);
            by += 32;
            return Math.Max(by, room.Bottom + 6);
        }

        void Bar(string[] icon, string name, double v, int x, int y, int w, Color c)
        {
            Icon1(icon, x, y + 4);
            Text1(name, x + 11, y + 2, Ink);
            var bar = new Rectangle(x + 56, y, w - 56, 16);
            RoundFill(FrameC, bar, 2);
            RoundFill(Color.FromArgb(250, 244, 248), new Rectangle(bar.X + 1, bar.Y + 1, bar.Width - 2, bar.Height - 2), 2);
            int full = bar.Width - 4;
            int fill = (int)(full * Math.Max(0, Math.Min(100, v)) / 100);
            if (fill > 0)
            {
                var col = v < 25 && anim % 6 < 3 ? Color.FromArgb(255, 110, 120) : c;
                RoundFill(col, new Rectangle(bar.X + 2, bar.Y + 2, fill, bar.Height - 4), fill > 2 ? 1 : 0);
                // 반짝 줄무늬
                for (int sx = bar.X + 2 + (anim % 8); sx < bar.X + 2 + fill - 2; sx += 8) Fill(Light(col, 30), sx, bar.Y + 4, 2, bar.Height - 8);
                Fill(Color.FromArgb(140, 255, 255, 255), bar.X + 3, bar.Y + 3, Math.Max(0, fill - 2), 1);
            }
            string n = ((int)Math.Round(v)).ToString();
            Text1(n, bar.Right - TextW(n) - 5, bar.Y + 2, Ink);
        }

        // ---------------- 옷장 ----------------
        int DrawShop(int y)
        {
            string[] f = { "전체", "모자", "얼굴", "목" };
            for (int i = 0; i < f.Length; i++)
            {
                int idx = i;
                Button(new Rectangle(10 + i * 56, y, 52, 20), f[i], shopFilter == i ? Pink : White, () => { shopFilter = idx; scroll[1] = 0; });
            }
            Text1("코인으로 사서 입어요", LW - 14 - TextW("코인으로 사서 입어요"), y + 4, Ink2);
            y += 30;
            int col = 0, cw = 100, ch = 126, gap = 5, x0 = 10;
            string[] slots = { null, "head", "face", "neck" };
            foreach (var o in Catalog.Outfits)
            {
                if (slots[shopFilter] != null && o.Slot != slots[shopFilter]) continue;
                int cx = x0 + col * (cw + gap), cy = y;
                bool owned = game.OwnedItems.Contains(o.Id);
                bool wearing = game.Wearing(o);
                var card = new Rectangle(cx, cy, cw, ch - 8);
                Card(card, wearing ? Color.FromArgb(255, 240, 246) : White, wearing ? Pink : (Color?)null);
                Stage(new Rectangle(cx + 4, cy + 4, cw - 8, 62));
                var look = game.Look.Clone();
                if (o.Slot == "head") look.Head = o.Id; else if (o.Slot == "face") look.Face = o.Id; else look.Neck = o.Id;
                var st = G.Save();
                G.SetClip(Rectangle.Intersect(new Rectangle(cx + 4, cy + 4, cw - 8, 62), new Rectangle(4, TOP, LW - 8, BOTTOM - TOP)));
                bool hov = card.Contains(mouse);
                Pixel.DrawPet(G, look, MonggleNyang.Frame.Of(Pose.Stand, wearing || hov ? Eyes.Happy : Eyes.Open), false, cx + cw / 2 - 42, cy - 8 - (hov ? 2 : 0), 2);
                G.Restore(st);
                if (wearing) Icon1(IcoHeart, cx + cw - 13, cy + 7);
                Text1(Fit(o.Name, cw - 12), cx + 7, cy + 70, Ink);
                var oo = o;
                var br = new Rectangle(cx + 6, cy + 88, cw - 12, 22);
                if (wearing) Button(br, "벗기", Gray, () => game.Wear(oo));
                else if (owned) Button(br, "입기", Mint, () => game.Wear(oo));
                else PriceButton(br, o.Price, () => { if (game.Buy(oo)) Status(oo.Name + "을(를) 샀어요!"); }, game.Coins >= o.Price,
                    game.Coins >= o.Price ? o.Name + " 사기" : "코인이 " + (o.Price - game.Coins) + "개 더 필요해요");
                col++;
                if (col == 4) { col = 0; y += ch; }
            }
            if (col != 0) y += ch;
            return y;
        }

        /// <summary>카드 위쪽의 작은 무대 (펫이 서 있는 곳).</summary>
        void Stage(Rectangle r)
        {
            Fill(Color.FromArgb(255, 246, 250), r.X, r.Y, r.Width, r.Height);
            Fill(Color.FromArgb(255, 232, 242), r.X, r.Bottom - 14, r.Width, 14);
            RoundFill(Color.FromArgb(255, 214, 230), new Rectangle(r.X + r.Width / 2 - 26, r.Bottom - 10, 52, 6), 2);
        }

        // ---------------- 도감 ----------------
        int DrawDex(int y)
        {
            Section("품종 도감  " + game.OwnedBreeds.Count + " / " + Catalog.Breeds.Count, IcoStar, 12, y);
            Text1("털옷을 모아서 바꿔 입혀요", LW - 14 - TextW("털옷을 모아서 바꿔 입혀요"), y, Ink2);
            y += 18;
            int col = 0, cw = 100, ch = 118;
            foreach (var b in Catalog.Breeds)
            {
                int cx = 10 + col * (cw + 5), cy = y;
                bool owned = game.OwnedBreeds.Contains(b.Id);
                bool cur = game.Look.Breed == b.Id;
                var card = new Rectangle(cx, cy, cw, ch - 8);
                Card(card, cur ? Color.FromArgb(255, 240, 246) : White, cur ? Pink : (Color?)null);
                Stage(new Rectangle(cx + 4, cy + 4, cw - 8, 64));
                var st = G.Save();
                G.SetClip(Rectangle.Intersect(new Rectangle(cx + 4, cy + 4, cw - 8, 64), new Rectangle(4, TOP, LW - 8, BOTTOM - TOP)));
                Pixel.DrawPet(G, new Look { Breed = b.Id }, MonggleNyang.Frame.Of(Pose.Sit, cur ? Eyes.Happy : Eyes.Open), false, cx + cw / 2 - 34, cy, 2);
                G.Restore(st);
                if (!owned)
                {
                    // 아직 못 모은 품종은 뿌옇게
                    using (var fog = new SolidBrush(Color.FromArgb(120, 255, 247, 250))) G.FillRectangle(fog, cx + 4, cy + 4, cw - 8, 64);
                    Text1("?", cx + cw - 14, cy + 8, Ink2);
                }
                if (new Rectangle(cx, cy, cw, 68).Contains(mouse)) hint = b.Name + ": " + b.Desc;
                Text1(b.Name, cx + 7, cy + 70, owned ? Ink : Ink2);
                var bb = b;
                var br = new Rectangle(cx + 6, cy + 84, cw - 12, 20);
                if (cur) Button(br, "지금 모습", Pink, null, true, b.Desc);
                else if (owned) Button(br, "바꾸기", Mint, () => game.ChangeBreed(bb), true, b.Desc);
                else PriceButton(br, b.Price, () => { if (game.UnlockBreed(bb)) Status(bb.Name + "을(를) 모았어요!"); }, game.Coins >= b.Price,
                    game.Coins >= b.Price ? b.Name + " 모으기: " + b.Desc : "코인이 " + (b.Price - game.Coins) + "개 더 필요해요");
                col++;
                if (col == 4) { col = 0; y += ch; }
            }
            if (col != 0) y += ch;

            y += 4;
            Section("모은 친구들  " + game.Friends.Count, IcoPaw, 12, y);
            Text1("친구 펫 탭에서 모아요", LW - 14 - TextW("친구 펫 탭에서 모아요"), y, Ink2);
            y += 18;
            if (game.Friends.Count == 0)
            {
                Card(new Rectangle(10, y, LW - 24, 40), White);
                Text1("아직 모은 친구가 없어요. 다른 사람의 펫을 구경하러 가 볼까요?", 20, y + 14, Ink2);
                return y + 48;
            }
            return FriendGrid(y, game.Friends, true);
        }

        int FriendGrid(int y, List<FriendPet> list, bool collected)
        {
            int col = 0, cw = 100, ch = 138;
            foreach (var p in list)
            {
                int cx = 10 + col * (cw + 5), cy = y;
                var card = new Rectangle(cx, cy, cw, ch - 8);
                Card(card, White);
                Stage(new Rectangle(cx + 4, cy + 4, cw - 8, 60));
                var st = G.Save();
                G.SetClip(Rectangle.Intersect(new Rectangle(cx + 4, cy + 4, cw - 8, 60), new Rectangle(4, TOP, LW - 8, BOTTOM - TOP)));
                bool hov = new Rectangle(cx, cy, cw, 90).Contains(mouse);
                Pixel.DrawPet(G, p.Look, MonggleNyang.Frame.Of(Pose.Stand, hov ? Eyes.Happy : Eyes.Open), false, cx + cw / 2 - 42, cy - 10, 2);
                G.Restore(st);
                if (hov) hint = p.Name + " (by " + p.Owner + ")" + (p.Message != "" ? ": " + p.Message : "");
                Text1(Fit(p.Name, cw - 12), cx + 7, cy + 66, Ink);
                Text1(Fit("by " + p.Owner, cw - 12), cx + 7, cy + 80, Ink2);
                var pp = p;
                bool have = game.Friends.Exists(f => f.Id == p.Id);
                var br = new Rectangle(cx + 6, cy + 98, cw - 12, 22);
                if (collected)
                    Button(br, "놀러 오기", Mint, () => { Program.Visit(pp); Status(pp.Name + "가 바탕화면에 놀러 왔어요!"); }, true, null, IcoPaw);
                else
                {
                    Button(new Rectangle(br.X, br.Y, 42, 22), have ? "♥" : "모으기", have ? Gray : Lemon, () => game.Collect(pp), !have, have ? "이미 도감에 있어요" : "도감에 모으면 +3 코인");
                    Button(new Rectangle(br.X + 45, br.Y, br.Width - 45, 22), "놀러", Mint, () => { Program.Visit(pp); Status(pp.Name + "가 바탕화면에 놀러 왔어요!"); }, true, "바탕화면에 몇 분 동안 놀러 와요");
                }
                col++;
                if (col == 4) { col = 0; y += ch; }
            }
            if (col != 0) y += ch;
            return y;
        }

        // ---------------- 친구 펫 (구경 + 공유) ----------------
        int DrawFriends(int y)
        {
            var box = new Rectangle(10, y, LW - 24, 80);
            Card(box, Color.FromArgb(255, 251, 236), Color.FromArgb(242, 206, 150));
            var st = G.Save();
            G.SetClip(Rectangle.Intersect(new Rectangle(box.X + 2, box.Y + 2, 72, 76), new Rectangle(4, TOP, LW - 8, BOTTOM - TOP)));
            Pixel.DrawPet(G, game.Look, MonggleNyang.Frame.Of(Pose.Sit, (anim / 8) % 3 == 0 ? Eyes.Closed : Eyes.Happy), false, box.X - 6, box.Y + 10, 2);
            G.Restore(st);
            Section("내 펫 공유하기", IcoHeart, box.X + 74, box.Y + 9);
            bool logged = game.GitHubTokenProtected != "";
            Text1(logged ? "GitHub: " + game.GitHubLogin : "처음 한 번만 로그인하면 돼요", box.X + 85, box.Y + 24, Ink2);
            Text1("한마디", box.X + 74, box.Y + 54, Ink);
            msgRect = new Rectangle(box.X + 112, box.Y + 50, 150, 20);
            InputBox(msgRect);
            var main = new Rectangle(box.Right - 124, box.Y + 9, 116, 30);
            if (logged)
                Button(main, busy ? "보내는 중..." : "원터치 공유!", Pink, Share, !busy, "내 펫을 모두의 펫 목록에 올려요 (하루 첫 공유 +30 코인)", IcoHeart);
            else
                Button(main, "GitHub 로그인", Lilac, StartLogin, !busy, "한 번 로그인하면 다음부터는 버튼 하나로 공유돼요");
            Button(new Rectangle(box.Right - 124, box.Y + 48, 116, 22), "목록 사이트", White, () => Open(GitHub.RepoUrl + "/tree/main/pets"));
            y += 90;

            Section("모두의 펫  " + (gallery == null ? "" : gallery.Count.ToString()), IcoPaw, 12, y + 4);
            Button(new Rectangle(LW - 104, y, 90, 20), loading ? "불러오는 중" : "새로고침", White, LoadGallery, !loading);
            y += 26;
            if (gallery == null || gallery.Count == 0)
            {
                Card(new Rectangle(10, y, LW - 24, 40), White);
                Text1(loading ? "펫 목록을 불러오고 있어요" + new string('.', anim % 4) : gallery == null ? "새로고침을 눌러 펫 목록을 불러와요." : "아직 공유된 펫이 없어요. 첫 번째로 공유해 볼까요?", 20, y + 14, Ink2);
                return y + 48;
            }
            return FriendGrid(y, gallery, false);
        }

        void InputBox(Rectangle r)
        {
            RoundFill(FrameC, new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), 2);
            RoundFill(White, r, 1);
            Fill(Color.FromArgb(255, 236, 244), r.X + 1, r.Y + 1, r.Width - 2, 1);
        }

        void PlaceBoxes()
        {
            Place(msgBox, tab == 3 && overlay == null ? msgRect : Rectangle.Empty);
            Place(nameBox, tab == 4 && overlay == null ? nameRect : Rectangle.Empty);
            Place(tokenBox, overlay == "token" ? tokenRect : Rectangle.Empty);
        }

        void Place(TextBox box, Rectangle r)
        {
            bool show = r != Rectangle.Empty && ((r.Y >= TOP && r.Bottom <= BOTTOM) || box == tokenBox);
            if (show)
            {
                int x = (r.X + 4) * Z, w = (r.Width - 8) * Z;
                int y = r.Y * Z + (r.Height * Z - box.Height) / 2;
                if (box.Left != x || box.Top != y || box.Width != w) box.SetBounds(x, y, w, box.Height);
                if (!box.Visible) box.Visible = true;
            }
            else if (box.Visible) box.Visible = false;
        }

        void LoadGallery()
        {
            if (loading) return;
            loading = true;
            status = "펫 목록을 불러오는 중...";
            string token = game.GitHubToken;
            var task = GitHub.ListPets(token);
            task.ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    loading = false;
                    if (t.IsFaulted) Status("목록을 불러오지 못했어요: " + t.Exception.GetBaseException().Message, 8);
                    else { gallery = t.Result; Status("펫 " + gallery.Count + "마리를 불러왔어요!"); }
                }));
            });
        }

        void Share()
        {
            if (busy) return;
            busy = true;
            var pet = new FriendPet { Name = game.PetName, Message = msgBox.Text.Trim(), Look = game.Look.Clone() };
            string token = game.GitHubToken;
            Action<string> progress = s => { if (!IsDisposed) BeginInvoke((Action)(() => Status(s, 30))); };
            GitHub.SharePet(token, pet, progress).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    busy = false;
                    if (t.IsFaulted) { Status("공유 실패: " + t.Exception.GetBaseException().Message, 10); return; }
                    sharedUrl = t.Result;
                    game.Shared();
                    overlay = "shared";
                    Status("공유 완료!");
                    gallery = null;
                    LoadGallery();
                }));
            });
        }

        void StartLogin()
        {
            cancelLogin = false;
            if (!GitHub.HasOAuth) { overlay = "token"; tokenBox.Text = ""; Invalidate(); return; }
            busy = true;
            Status("로그인 코드를 받는 중...", 20);
            GitHub.StartDeviceLogin().ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    busy = false;
                    if (t.IsFaulted) { Status(t.Exception.GetBaseException().Message, 10); overlay = "token"; return; }
                    device = t.Result;
                    overlay = "device";
                    try { Clipboard.SetText(device.User); } catch { }
                    Open(device.Uri);
                    WaitLogin();
                }));
            });
        }

        void WaitLogin()
        {
            var dc = device;
            GitHub.WaitDeviceLogin(dc, () => cancelLogin || IsDisposed).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    if (t.IsFaulted) { Status(t.Exception.GetBaseException().Message, 10); overlay = null; return; }
                    if (t.Result == null) { if (overlay == "device") overlay = null; return; }
                    FinishLogin(t.Result);
                }));
            });
        }

        void FinishLogin(string token)
        {
            busy = true;
            Status("GitHub 계정 확인 중...", 20);
            GitHub.GetLogin(token).ContinueWith(t =>
            {
                if (IsDisposed) return;
                BeginInvoke((Action)(() =>
                {
                    busy = false;
                    if (t.IsFaulted || string.IsNullOrEmpty(t.Result)) { Status("로그인에 실패했어요. 토큰을 확인해 주세요.", 10); return; }
                    game.GitHubLogin = t.Result;
                    game.GitHubToken = token;
                    overlay = null;
                    tokenBox.Text = "";
                    Status(t.Result + " 님, 로그인됐어요! 이제 원터치로 공유할 수 있어요.", 8);
                    Sound.Play("buy");
                }));
            });
        }


        void DrawOverlay()
        {
            using (var b = new SolidBrush(Color.FromArgb(150, 110, 68, 96))) G.FillRectangle(b, 0, 0, LW, LH);
            var box = new Rectangle(44, 64, LW - 88, 214);
            Card(box, Bg, FrameC);
            Fill(Head, box.X + 2, box.Y + 2, box.Width - 4, 22);
            int x = box.X + 16, y = box.Y + 8;
            if (overlay == "device" && device != null)
            {
                TextOutlined("GitHub 로그인", x, y, FrameC, White); y += 26;
                Text1("열린 브라우저에 아래 코드를 넣어 주세요.", x, y, Ink); y += 14;
                Text1("(코드는 이미 복사해 뒀어요. 붙여넣기만 하면 돼요!)", x, y, Ink2); y += 22;
                var code = new Rectangle(x, y, box.Width - 32, 40);
                Card(code, White);
                using (var big = Pixel.Font(22)) { int w = TextW(device.User, big); Text1(device.User, code.X + (code.Width - w) / 2, code.Y + 9, Ink, big); }
                y += 52;
                Text1("승인하면 자동으로 로그인돼요" + new string('.', anim % 4), x, y, Ink); y += 22;
                Button(new Rectangle(x, y, 120, 24), "다시 열기", Sky, () => { try { Clipboard.SetText(device.User); } catch { } Open(device.Uri); });
                Button(new Rectangle(box.Right - 16 - 90, y, 90, 24), "취소", Gray, () => { cancelLogin = true; overlay = null; });
            }
            else if (overlay == "token")
            {
                TextOutlined("GitHub 로그인 (토큰)", x, y, FrameC, White); y += 26;
                Text1("1. 아래 버튼으로 토큰 만들기 페이지를 열어요.", x, y, Ink); y += 14;
                Text1("2. 맨 아래 'Generate token'을 누르고 복사해요.", x, y, Ink); y += 14;
                Text1("3. 여기에 붙여 넣고 로그인을 눌러요.", x, y, Ink); y += 14;
                Text1("   (토큰은 이 PC에만 암호화해서 저장해요)", x, y, Ink2); y += 20;
                Button(new Rectangle(x, y, 170, 24), "토큰 만들기 페이지 열기", Sky,
                    () => Open("https://github.com/settings/tokens/new?scopes=public_repo&description=MonggleNyang"));
                y += 32;
                tokenRect = new Rectangle(x, y, box.Width - 32, 20);
                InputBox(tokenRect);
                y += 30;
                Button(new Rectangle(x, y, 120, 24), busy ? "확인 중..." : "로그인", Pink, () => { var t = tokenBox.Text.Trim(); if (t.Length > 10) FinishLogin(t); }, !busy, null, IcoHeart);
                Button(new Rectangle(box.Right - 16 - 90, y, 90, 24), "취소", Gray, () => { overlay = null; });
            }
            else if (overlay == "shared")
            {
                TextOutlined("공유 완료!", x, y, FrameC, White); y += 30;
                Pixel.DrawPet(G, game.Look, MonggleNyang.Frame.Of(Pose.Jump, Eyes.Happy), false, box.Right - 116, box.Y + 40, 3);
                for (int i = 0; i < 3; i++) Icon1(IcoHeart, box.Right - 120 + i * 30, box.Y + 34 - ((anim + i * 3) % 6), 1);
                Text1(game.PetName + "를 펫 목록에 보냈어요.", x, y, Ink); y += 14;
                Text1(string.Equals(game.GitHubLogin, GitHub.Owner, StringComparison.OrdinalIgnoreCase)
                    ? "바로 목록에 올라갔어요!" : "주인이 확인하면 목록에 올라가요.", x, y, Ink2);
                y += 70;
                Button(new Rectangle(x, y, 120, 24), "올라간 곳 보기", Sky, () => Open(sharedUrl));
                Button(new Rectangle(x + 126, y, 90, 24), "좋아요!", Pink, () => { overlay = null; }, true, null, IcoHeart);
            }
            else overlay = null;
            Text1(Fit(status, box.Width - 32), x, box.Bottom - 18, Ink2);
        }

        // ---------------- 설정 ----------------
        int DrawSettings(int y)
        {
            var card = new Rectangle(10, y, LW - 24, 236);
            Card(card, White);
            int lx = 104;
            y += 8;

            Row(ref y, "펫 이름", IcoHeart);
            nameRect = new Rectangle(lx, y - 25, 130, 20);
            InputBox(nameRect);
            Button(new Rectangle(lx + 138, y - 26, 64, 22), "바꾸기", Mint, () =>
            {
                var n = nameBox.Text.Trim();
                if (n.Length == 0) return;
                game.PetName = n;
                game.SaveSoon();
                game.Raise();
                Text = "몽글냥 - " + n;
                Status("이름을 " + n + "(으)로 바꿨어요!");
            });

            Row(ref y, "난이도", IcoStar);
            string[] ds = { "easy", "normal", "hard" };
            for (int i = 0; i < 3; i++)
            {
                string d = ds[i];
                Button(new Rectangle(lx + i * 68, y - 26, 64, 22), GameState.DifficultyName(d), game.Difficulty == d ? Pink : White,
                    () => { game.Difficulty = d; game.SaveSoon(); game.Raise(); Status("난이도: " + GameState.DifficultyName(d)); }, true,
                    d == "easy" ? "수치가 천천히 줄어요" : d == "hard" ? "수치가 빨리 줄어요. 다마고치 고수용!" : "적당한 속도로 줄어요");
            }

            Row(ref y, "효과음", IcoSmile);
            Toggle(new Rectangle(lx, y - 25, 34, 18), game.SoundOn, () => { game.SoundOn = !game.SoundOn; game.SaveSoon(); });
            Button(new Rectangle(lx + 80, y - 26, 22, 22), "-", White, () => { game.Volume = Math.Max(0, game.Volume - 10); game.SaveSoon(); Sound.Play("meow"); });
            TextC(game.Volume.ToString(), new Rectangle(lx + 104, y - 26, 30, 22), Ink);
            Button(new Rectangle(lx + 136, y - 26, 22, 22), "+", White, () => { game.Volume = Math.Min(100, game.Volume + 10); game.SaveSoon(); Sound.Play("meow"); });
            Button(new Rectangle(lx + 164, y - 26, 64, 22), "야옹?", Sky, () => Sound.Play("meow"));

            Row(ref y, "펫 크기", IcoPaw);
            string[] sz = { "꼬마", "보통", "크게", "왕큼" };
            for (int i = 0; i < 4; i++)
            {
                int s = i + 1;
                Button(new Rectangle(lx + i * 52, y - 26, 48, 22), sz[i], game.Scale == s ? Pink : White,
                    () => { game.Scale = s; game.SaveSoon(); Program.RescalePets(); });
            }

            Row(ref y, "자동 시작", IcoBolt);
            Toggle(new Rectangle(lx, y - 25, 34, 18), game.AutoStart,
                () => { game.AutoStart = !game.AutoStart; AutoStart.Apply(game.AutoStart); game.SaveSoon(); }, "컴퓨터를 켜면 몽글냥이 자동으로 나와요");

            Row(ref y, "GitHub", IcoRibbon);
            if (game.GitHubTokenProtected != "")
            {
                Text1(game.GitHubLogin, lx, y - 22, Ink);
                Button(new Rectangle(lx + 120, y - 26, 76, 22), "로그아웃", White, () => { game.GitHubToken = ""; game.GitHubLogin = ""; Status("로그아웃했어요."); });
            }
            else Button(new Rectangle(lx, y - 26, 90, 22), "로그인", Lilac, () => { ShowTab(3); StartLogin(); });

            Row(ref y, "기타", IcoGear, false);
            Button(new Rectangle(lx, y - 26, 96, 22), "저장 폴더", White, () => Open(GameState.Dir));
            Button(new Rectangle(lx + 100, y - 26, 90, 22), "저장소 보기", White, () => Open(GitHub.RepoUrl));
            Button(new Rectangle(lx + 194, y - 26, 104, 22), "몽글냥 끄기", Gray, Program.Quit, true, "몽글냥을 완전히 꺼요 (트레이 아이콘도 사라져요)");

            y = card.Bottom + 8;
            Text1("몽글냥 v" + Program.Version + " · 그림, 소리, 코드 모두 몽글냥 직접 제작", 14, y, Ink2);
            Text1("글꼴: 갈무리 (SIL Open Font License)", 14, y + 14, Ink2);
            return y + 30;
        }

        void Row(ref int y, string label, string[] icon, bool line = true)
        {
            Icon1(icon, 22, y + 8);
            Text1(label, 34, y + 6, Ink);
            if (line) for (int x = 20; x < LW - 26; x += 4) Fill(SoftShadow, x, y + 27, 2, 1);
            y += 32;
        }

        static void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }
}
