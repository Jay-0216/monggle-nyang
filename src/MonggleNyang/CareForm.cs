using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace MonggleNyang
{
    /// <summary>
    /// 돌보기 창: 내 펫 / 옷장 / 도감 / 친구 펫 / 설정.
    /// 버튼과 카드를 전부 직접 도트 스타일로 그려요 (작은 픽셀 화면을 Z배 확대).
    /// </summary>
    public sealed class CareForm : Form
    {
        const int LW = 420, LH = 336;          // 논리 크기 (도트 단위)
        const int TOP = 60, BOTTOM = 322;       // 내용 영역

        static readonly Color Bg = Color.FromArgb(255, 246, 232);
        static readonly Color Ink = Color.FromArgb(91, 74, 122);
        static readonly Color Ink2 = Color.FromArgb(150, 132, 170);
        static readonly Color Panel = Color.White;
        static readonly Color Pink = Color.FromArgb(255, 160, 190);
        static readonly Color PinkD = Color.FromArgb(255, 120, 160);
        static readonly Color Mint = Color.FromArgb(150, 228, 200);
        static readonly Color Sky = Color.FromArgb(168, 220, 255);
        static readonly Color Lemon = Color.FromArgb(255, 226, 138);
        static readonly Color Gray = Color.FromArgb(225, 220, 230);
        static readonly Color Lilac = Color.FromArgb(214, 196, 255);

        sealed class Btn
        {
            public Rectangle R;
            public Action Click;
            public bool Enabled = true;
            public string Hint;
        }

        readonly GameState game;
        readonly int Z;
        readonly Font font, small;
        readonly List<Btn> btns = new List<Btn>();
        Point mouse = new Point(-1, -1);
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

        public CareForm(GameState game, int startTab)
        {
            this.game = game;
            tab = startTab;
            float dpi;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            Z = Math.Max(2, (int)Math.Round(2 * dpi));
            var wa = Screen.PrimaryScreen.WorkingArea;
            while (Z > 1 && (LW * Z > wa.Width || LH * Z > wa.Height - 40)) Z--;

            Text = "몽글냥 - " + game.PetName + " 돌보기";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(LW * Z, LH * Z);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Pixel.MakeIcon(game.Look); } catch { }

            font = Pixel.Font(11);
            small = Pixel.Font(11);

            var boxFont = new Font("Malgun Gothic", 9f * Z / 2f);
            nameBox = new TextBox { Font = boxFont, MaxLength = 10, BorderStyle = BorderStyle.FixedSingle, Visible = false, BackColor = Color.White, ForeColor = Ink };
            msgBox = new TextBox { Font = boxFont, MaxLength = 30, BorderStyle = BorderStyle.FixedSingle, Visible = false, BackColor = Color.White, ForeColor = Ink };
            tokenBox = new TextBox { Font = boxFont, MaxLength = 200, BorderStyle = BorderStyle.FixedSingle, Visible = false, UseSystemPasswordChar = true };
            Controls.Add(nameBox); Controls.Add(msgBox); Controls.Add(tokenBox);
            nameBox.Text = game.PetName;
            msgBox.Text = "우리 " + game.PetName + " 귀엽죠?";

            timer.Tick += (s, e) => { anim++; Invalidate(); };
            timer.Start();
            game.Changed += OnGame;
            if (tab == 3 && gallery == null) LoadGallery();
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
            Cursor = HitBtn(mouse) != null ? Cursors.Hand : Cursors.Default;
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
            scroll[tab] = Math.Max(0, Math.Min(Math.Max(0, contentH - view), scroll[tab] - Math.Sign(e.Delta) * 36));
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { if (overlay != null) { overlay = null; cancelLogin = true; Invalidate(); } else Close(); }
        }

        // ================= 그리기 도우미 =================
        Graphics G;

        void Text1(string s, int x, int y, Color c, Font f = null)
        {
            using (var b = new SolidBrush(c)) G.DrawString(s, f ?? font, b, x, y, StringFormat.GenericTypographic);
        }

        int TextW(string s, Font f = null)
        {
            return (int)Math.Ceiling(G.MeasureString(s, f ?? font, 2000, StringFormat.GenericTypographic).Width);
        }

        void TextC(string s, Rectangle r, Color c, Font f = null)
        {
            int w = TextW(s, f);
            Text1(s, r.X + (r.Width - w) / 2, r.Y + (r.Height - 11) / 2, c, f);
        }

        /// <summary>글자가 너무 길면 ...으로 줄여요.</summary>
        string Fit(string s, int width)
        {
            if (TextW(s) <= width) return s;
            while (s.Length > 1 && TextW(s + "..") > width) s = s.Substring(0, s.Length - 1);
            return s + "..";
        }

        Btn Button(Rectangle r, string text, Color fill, Action click, bool enabled = true, string hintText = null)
        {
            bool hover = enabled && r.Contains(mouse) && overlayAllows(r);
            var f = !enabled ? Gray : hover ? Shade(fill) : fill;
            Pixel.Box(G, r, f, enabled ? Ink : Ink2, 1);
            // 아래쪽 그림자 한 줄
            using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) G.FillRectangle(b, r.X + 2, r.Bottom - 2, r.Width - 4, 1);
            TextC(text, new Rectangle(r.X, r.Y + (hover ? 1 : 0), r.Width, r.Height), enabled ? Ink : Ink2);
            var btn = new Btn { R = r, Click = click, Enabled = enabled, Hint = hintText };
            btns.Add(btn);
            if (hover && hintText != null) hint = hintText;
            return btn;
        }

        bool overlayDrawing;
        bool overlayAllows(Rectangle r) { return overlay == null || overlayDrawing; }

        static Color Shade(Color c)
        {
            return Color.FromArgb(Math.Max(0, c.R - 22), Math.Max(0, c.G - 22), Math.Max(0, c.B - 12));
        }

        void Card(Rectangle r, Color fill)
        {
            Pixel.Box(G, r, fill, Ink, 1);
        }

        void Coin(int x, int y)
        {
            Pixel.DrawSprite(G, Renderer.Coin, x, y, 2, Renderer.EffectColor);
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

            DrawHeader();
            DrawTabs();

            var clip = new Rectangle(0, TOP, LW, BOTTOM - TOP);
            var state = G.Save();
            G.SetClip(clip);
            int before = btns.Count;
            int y0 = TOP + 4 - scroll[tab];
            int end = y0;
            switch (tab)
            {
                case 0: end = DrawPet(y0); break;
                case 1: end = DrawShop(y0); break;
                case 2: end = DrawDex(y0); break;
                case 3: end = DrawFriends(y0); break;
                case 4: end = DrawSettings(y0); break;
            }
            contentH = end - y0 + 8;
            G.Restore(state);
            // 보이는 영역 밖 버튼은 누를 수 없게
            for (int i = btns.Count - 1; i >= before; i--)
            {
                var r = Rectangle.Intersect(btns[i].R, clip);
                if (r.Height < 6) btns.RemoveAt(i); else btns[i].R = r;
            }
            DrawScrollbar();
            DrawStatusBar();
            PlaceBoxes();

            mouse = saveMouse;
            if (hasOverlay)
            {
                btns.Clear();
                overlayDrawing = true;
                DrawOverlay();
                overlayDrawing = false;
            }
        }

        void DrawHeader()
        {
            using (var b = new SolidBrush(Pink)) G.FillRectangle(b, 0, 0, LW, 34);
            using (var b = new SolidBrush(Ink)) G.FillRectangle(b, 0, 34, LW, 1);
            // 작은 고양이 얼굴 + 제목
            var f = Frame.Of(Pose.Stand, anim % 25 == 0 ? Eyes.Closed : Eyes.Happy);
            var st = G.Save();
            G.SetClip(new Rectangle(4, 2, 30, 31));
            Pixel.DrawPet(G, game.Look, f, false, -8, 0, 1);
            G.Restore(st);
            Text1("몽글냥", 34, 6, Color.White);
            Text1("몽글냥", 33, 5, Ink);
            Text1(game.PetName + "와 함께 " + Hours() + "시간째", 33, 19, Color.White);
            // 코인
            string c = game.Coins.ToString("N0");
            int w = TextW(c) + 26;
            var r = new Rectangle(LW - w - 8, 8, w, 18);
            Pixel.Box(G, r, Lemon, Ink, 1);
            Coin(r.X + 4, r.Y + 4);
            Text1(c, r.X + 18, r.Y + 4, Ink);
        }

        string Hours()
        {
            return ((int)(game.CareMinutes / 60)).ToString();
        }

        void DrawTabs()
        {
            string[] names = { "내 펫", "옷장", "도감", "친구 펫", "설정" };
            int x = 6;
            for (int i = 0; i < names.Length; i++)
            {
                int w = 76;
                var r = new Rectangle(x, 38, w, 20);
                bool on = i == tab;
                int idx = i;
                bool hover = r.Contains(mouse);
                Pixel.Box(G, new Rectangle(r.X, r.Y + (on ? 0 : 2), r.Width, r.Height + (on ? 2 : 0)), on ? Color.White : hover ? Lilac : Gray, Ink, 1);
                TextC(names[i], new Rectangle(r.X, r.Y + (on ? 1 : 3), r.Width, r.Height), on ? Ink : Ink2);
                btns.Add(new Btn { R = r, Click = () => ShowTab(idx) });
                x += w + 6;
            }
            using (var b = new SolidBrush(Ink)) G.FillRectangle(b, 0, TOP - 1, LW, 1);
        }

        void DrawScrollbar()
        {
            int view = BOTTOM - TOP;
            if (contentH <= view) { scroll[tab] = 0; return; }
            scroll[tab] = Math.Min(scroll[tab], contentH - view);
            int h = Math.Max(16, view * view / contentH);
            int y = TOP + (view - h) * scroll[tab] / (contentH - view);
            using (var b = new SolidBrush(Gray)) G.FillRectangle(b, LW - 5, TOP + 2, 3, view - 4);
            using (var b = new SolidBrush(Ink2)) G.FillRectangle(b, LW - 5, y + 2, 3, h - 4);
        }

        void DrawStatusBar()
        {
            using (var b = new SolidBrush(Color.FromArgb(255, 236, 214))) G.FillRectangle(b, 0, BOTTOM, LW, LH - BOTTOM);
            using (var b = new SolidBrush(Ink)) G.FillRectangle(b, 0, BOTTOM, LW, 1);
            string s = hint != "" ? hint : (DateTime.Now < statusUntil || busy || loading ? status : Mood());
            Text1(Fit(s, LW - 12), 6, BOTTOM + 2, Ink);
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
            // 방 그림
            var room = new Rectangle(8, y, 150, 188);
            Card(room, Color.FromArgb(255, 236, 244));
            using (var b = new SolidBrush(Color.FromArgb(255, 214, 160))) G.FillRectangle(b, room.X + 2, room.Y + 130, room.Width - 4, room.Height - 132);
            using (var b = new SolidBrush(Color.FromArgb(240, 190, 140)))
                for (int i = 0; i < 6; i++) G.FillRectangle(b, room.X + 2, room.Y + 136 + i * 8, room.Width - 4, 1);
            // 창문
            var win = new Rectangle(room.X + 96, room.Y + 12, 40, 34);
            Pixel.Box(G, win, Sky, Ink, 1);
            using (var b = new SolidBrush(Ink)) { G.FillRectangle(b, win.X + 20, win.Y, 1, win.Height); G.FillRectangle(b, win.X, win.Y + 17, win.Width, 1); }
            Pixel.DrawSprite(G, Renderer.Heart, room.X + 14, room.Y + 16 + (anim / 3) % 2, 2, Renderer.EffectColor);

            var f = Frame.Of(Pose.Sit);
            f.Tail = (anim / 3) % 2;
            if (game.Asleep) { f.Pose = Pose.Loaf; f.Eyes = Eyes.Closed; }
            else if (game.IsSad) { f.Eyes = Eyes.Sad; f.Ears = Ears.Down; }
            else if (game.Average >= 75) f.Eyes = (anim / 12) % 3 == 0 ? Eyes.Happy : Eyes.Open;
            if (!game.Asleep && anim % 22 == 0) f.Eyes = Eyes.Closed;
            Pixel.DrawPet(G, game.Look, f, false, room.X + 11, room.Y + 34, 4);
            if (game.Asleep) Pixel.DrawSprite(G, Renderer.Zz, room.X + 120, room.Y + 60 - (anim % 8), 2, Renderer.EffectColor);

            Text1(Fit(game.PetName, 140), room.X + 6, room.Bottom + 6, Ink);
            Text1(Catalog.GetBreed(game.Look.Breed).Name + " · 난이도 " + GameState.DifficultyName(game.Difficulty), room.X + 6, room.Bottom + 20, Ink2);

            // 수치
            int x = 168, w = 244;
            var statBox = new Rectangle(x, y, w, 96);
            Card(statBox, Panel);
            Bar("포만감", game.Hunger, new Rectangle(x + 8, y + 8, w - 16, 18), Color.FromArgb(255, 170, 100));
            Bar("기분", game.Fun, new Rectangle(x + 8, y + 29, w - 16, 18), Color.FromArgb(255, 130, 170));
            Bar("청결", game.Clean, new Rectangle(x + 8, y + 50, w - 16, 18), Color.FromArgb(110, 190, 255));
            Bar("에너지", game.Energy, new Rectangle(x + 8, y + 71, w - 16, 18), Color.FromArgb(130, 210, 140));

            int by = y + 104;
            Text1("밥 주기", x, by, Ink);
            by += 14;
            Button(new Rectangle(x, by, 78, 22), "사료 (무료)", Lemon, () => game.Feed("kibble"), true, "포만감 +25");
            Button(new Rectangle(x + 83, by, 78, 22), "생선  5", Lemon, () => game.Feed("fish"), game.Coins >= 5, "포만감 +45, 기분 +5 (5코인)");
            Button(new Rectangle(x + 166, by, 78, 22), "츄르  8", Lemon, () => game.Feed("churu"), game.Coins >= 8, "포만감 +30, 기분 +20 (8코인)");
            by += 30;
            Text1("놀아주기", x, by, Ink);
            by += 14;
            Button(new Rectangle(x, by, 120, 22), "털실 공", Pink, () => game.Play("ball"), true, "기분 +15, 에너지 -5");
            Button(new Rectangle(x + 124, by, 120, 22), "낚싯대", Pink, () => game.Play("rod"), true, "기분 +22, 에너지 -8");
            by += 30;
            Text1("돌보기", x, by, Ink);
            by += 14;
            Button(new Rectangle(x, by, 120, 22), "목욕하기", Sky, () => game.Bath(), true, "청결 +45 (물은 조금 싫어해요)");
            Button(new Rectangle(x + 124, by, 120, 22), game.Asleep ? "깨우기" : "재우기", Mint, () => game.ToggleSleep(), true, "자는 동안 에너지가 차고 다른 수치는 천천히 줄어요");
            by += 30;
            Text1("돌볼 때마다 코인을 받아요. 바탕화면 펫을 더블클릭해도 열려요.", 8, Math.Max(by, room.Bottom + 38), Ink2);
            return Math.Max(by, room.Bottom + 52);
        }

        void Bar(string name, double v, Rectangle r, Color c)
        {
            Text1(name, r.X, r.Y + 3, Ink);
            var bar = new Rectangle(r.X + 48, r.Y + 2, r.Width - 80, r.Height - 4);
            Pixel.Box(G, bar, Color.FromArgb(245, 240, 248), Ink, 1);
            int fill = (int)((bar.Width - 4) * Math.Max(0, Math.Min(100, v)) / 100);
            if (fill > 0)
            {
                using (var b = new SolidBrush(v < 25 && anim % 6 < 3 ? Color.FromArgb(255, 90, 90) : c)) G.FillRectangle(b, bar.X + 2, bar.Y + 2, fill, bar.Height - 4);
                using (var b = new SolidBrush(Color.FromArgb(90, 255, 255, 255))) G.FillRectangle(b, bar.X + 2, bar.Y + 2, fill, 2);
            }
            Text1(((int)Math.Round(v)).ToString(), bar.Right + 6, r.Y + 3, Ink);
        }

        // ---------------- 옷장 ----------------
        int DrawShop(int y)
        {
            string[] f = { "전체", "모자", "얼굴", "목" };
            for (int i = 0; i < f.Length; i++)
            {
                int idx = i;
                Button(new Rectangle(8 + i * 58, y, 54, 18), f[i], shopFilter == i ? Pink : Color.White, () => { shopFilter = idx; scroll[1] = 0; });
            }
            Text1("코인으로 사고, 눌러서 입고 벗어요", 250, y + 4, Ink2);
            y += 26;
            int col = 0, x0 = 8, cw = 98, ch = 120, gap = 4;
            string[] slots = { null, "head", "face", "neck" };
            foreach (var o in Catalog.Outfits)
            {
                if (slots[shopFilter] != null && o.Slot != slots[shopFilter]) continue;
                int cx = x0 + col * (cw + gap), cy = y;
                bool owned = game.OwnedItems.Contains(o.Id);
                bool wearing = game.Wearing(o);
                var card = new Rectangle(cx, cy, cw, ch - 4);
                Card(card, wearing ? Color.FromArgb(255, 236, 244) : Panel);
                // 입어 보기 미리보기
                var look = game.Look.Clone();
                if (o.Slot == "head") look.Head = o.Id; else if (o.Slot == "face") look.Face = o.Id; else look.Neck = o.Id;
                var st = G.Save();
                G.SetClip(Rectangle.Intersect(new Rectangle(cx + 2, cy + 2, cw - 4, 60), new Rectangle(0, TOP, LW, BOTTOM - TOP)));
                Pixel.DrawPet(G, look, Frame.Of(Pose.Stand, wearing ? Eyes.Happy : Eyes.Open), false, cx + cw / 2 - 42, cy - 10, 2);
                G.Restore(st);
                Text1(Fit(o.Name, cw - 10), cx + 6, cy + 64, Ink);
                var oo = o;
                if (wearing) Button(new Rectangle(cx + 6, cy + 84, cw - 12, 22), "벗기", Gray, () => game.Wear(oo));
                else if (owned) Button(new Rectangle(cx + 6, cy + 84, cw - 12, 22), "입기", Mint, () => game.Wear(oo));
                else
                {
                    var b = Button(new Rectangle(cx + 6, cy + 84, cw - 12, 22), "    " + o.Price, Lemon, () => { if (game.Buy(oo)) Status(oo.Name + "을(를) 샀어요!"); }, game.Coins >= o.Price,
                        game.Coins >= o.Price ? o.Name + " 사기" : "코인이 " + (o.Price - game.Coins) + "개 더 필요해요");
                    Coin(b.R.X + b.R.Width / 2 - TextW("    " + o.Price) / 2 - 1, b.R.Y + 6);
                }
                col++;
                if (col == 4) { col = 0; y += ch; }
            }
            if (col != 0) y += ch;
            return y;
        }

        // ---------------- 도감 ----------------
        int DrawDex(int y)
        {
            int ownedCount = game.OwnedBreeds.Count;
            Text1("품종 도감  " + ownedCount + " / " + Catalog.Breeds.Count, 8, y, Ink);
            Text1("털옷을 모으고 바꿔 입혀요", 250, y, Ink2);
            y += 16;
            int col = 0, cw = 98, ch = 112;
            foreach (var b in Catalog.Breeds)
            {
                int cx = 8 + col * (cw + 4), cy = y;
                bool owned = game.OwnedBreeds.Contains(b.Id);
                bool cur = game.Look.Breed == b.Id;
                var card = new Rectangle(cx, cy, cw, ch - 4);
                Card(card, cur ? Color.FromArgb(255, 236, 244) : owned ? Panel : Color.FromArgb(240, 236, 244));
                var look = new Look { Breed = b.Id };
                var st = G.Save();
                G.SetClip(Rectangle.Intersect(new Rectangle(cx + 2, cy + 2, cw - 4, 64), new Rectangle(0, TOP, LW, BOTTOM - TOP)));
                Pixel.DrawPet(G, look, Frame.Of(Pose.Sit, cur ? Eyes.Happy : Eyes.Open), false, cx + cw / 2 - 34, cy - 2, 2);
                G.Restore(st);
                var r = new Rectangle(cx, cy, cw, 64);
                if (r.Contains(mouse)) hint = b.Name + ": " + b.Desc;
                Text1(owned ? b.Name : b.Name, cx + 6, cy + 66, owned ? Ink : Ink2);
                var bb = b;
                if (cur) Button(new Rectangle(cx + 6, cy + 82, cw - 12, 20), "지금 모습", Pink, null, true, b.Desc);
                else if (owned) Button(new Rectangle(cx + 6, cy + 82, cw - 12, 20), "바꾸기", Mint, () => game.ChangeBreed(bb), true, b.Desc);
                else
                {
                    var btn = Button(new Rectangle(cx + 6, cy + 82, cw - 12, 20), "    " + b.Price, Lemon, () => { if (game.UnlockBreed(bb)) Status(bb.Name + "을(를) 모았어요!"); },
                        game.Coins >= b.Price, game.Coins >= b.Price ? b.Name + " 모으기: " + b.Desc : "코인이 " + (b.Price - game.Coins) + "개 더 필요해요");
                    Coin(btn.R.X + btn.R.Width / 2 - TextW("    " + b.Price) / 2 - 1, btn.R.Y + 5);
                }
                col++;
                if (col == 4) { col = 0; y += ch; }
            }
            if (col != 0) y += ch;

            y += 6;
            Text1("모은 친구들  " + game.Friends.Count, 8, y, Ink);
            Text1("친구 펫 탭에서 수집할 수 있어요", 250, y, Ink2);
            y += 16;
            if (game.Friends.Count == 0)
            {
                Card(new Rectangle(8, y, 402, 40), Panel);
                Text1("아직 모은 친구가 없어요. 다른 사람의 펫을 구경하러 가 볼까요?", 16, y + 14, Ink2);
                return y + 48;
            }
            return FriendGrid(y, game.Friends, true);
        }

        int FriendGrid(int y, List<FriendPet> list, bool collected)
        {
            int col = 0, cw = 98, ch = 132;
            foreach (var p in list)
            {
                int cx = 8 + col * (cw + 4), cy = y;
                var card = new Rectangle(cx, cy, cw, ch - 4);
                Card(card, Panel);
                var st = G.Save();
                G.SetClip(Rectangle.Intersect(new Rectangle(cx + 2, cy + 2, cw - 4, 62), new Rectangle(0, TOP, LW, BOTTOM - TOP)));
                Pixel.DrawPet(G, p.Look, Frame.Of(Pose.Stand), false, cx + cw / 2 - 42, cy - 6, 2);
                G.Restore(st);
                if (new Rectangle(cx, cy, cw, 90).Contains(mouse))
                    hint = p.Name + " (by " + p.Owner + ")" + (p.Message != "" ? ": " + p.Message : "");
                Text1(Fit(p.Name, cw - 10), cx + 6, cy + 62, Ink);
                Text1(Fit("by " + p.Owner, cw - 10), cx + 6, cy + 76, Ink2);
                var pp = p;
                bool have = game.Friends.Exists(f => f.Id == p.Id);
                if (collected)
                    Button(new Rectangle(cx + 6, cy + 94, cw - 12, 22), "놀러 오게 하기", Mint, () => { Program.Visit(pp); Status(pp.Name + "가 바탕화면에 놀러 왔어요!"); });
                else
                {
                    Button(new Rectangle(cx + 6, cy + 94, 50, 22), have ? "수집함" : "수집", have ? Gray : Lemon, () => game.Collect(pp), !have, have ? "이미 도감에 있어요" : "도감에 모으면 +3 코인");
                    Button(new Rectangle(cx + 58, cy + 94, cw - 64, 22), "놀러", Mint, () => { Program.Visit(pp); Status(pp.Name + "가 바탕화면에 놀러 왔어요!"); }, true, "바탕화면에 몇 분 동안 놀러 와요");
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
            var box = new Rectangle(8, y, 402, 76);
            Card(box, Color.FromArgb(255, 248, 225));
            var st = G.Save();
            G.SetClip(Rectangle.Intersect(new Rectangle(box.X + 2, box.Y + 2, 70, 72), new Rectangle(0, TOP, LW, BOTTOM - TOP)));
            Pixel.DrawPet(G, game.Look, Frame.Of(Pose.Sit, Eyes.Happy), false, box.X - 8, box.Y + 6, 2);
            G.Restore(st);
            Text1("내 펫 공유하기", box.X + 70, box.Y + 8, Ink);
            bool logged = game.GitHubTokenProtected != "";
            Text1(logged ? "GitHub: " + game.GitHubLogin : "처음 한 번만 GitHub 로그인이 필요해요", box.X + 70, box.Y + 22, Ink2);
            Text1("한마디", box.X + 70, box.Y + 48, Ink);
            msgRect = new Rectangle(box.X + 108, box.Y + 44, 160, 18);
            Pixel.Box(G, new Rectangle(msgRect.X - 1, msgRect.Y - 1, msgRect.Width + 2, msgRect.Height + 2), Color.White, Ink, 1);
            if (logged)
                Button(new Rectangle(box.Right - 124, box.Y + 8, 116, 30), busy ? "보내는 중..." : "원터치 공유!", Pink, Share, !busy, "내 펫을 " + GitHub.Owner + "/" + GitHub.Repo + " 펫 목록에 올려요 (하루 첫 공유 +30 코인)");
            else
                Button(new Rectangle(box.Right - 124, box.Y + 8, 116, 30), "GitHub 로그인", Lilac, StartLogin, !busy, "한 번 로그인하면 다음부터는 버튼 하나로 공유돼요");
            Button(new Rectangle(box.Right - 124, box.Y + 44, 116, 22), "목록 사이트 열기", Color.White, () => Open(GitHub.RepoUrl + "/tree/main/pets"));
            y += 84;

            Text1("모두의 펫  " + (gallery == null ? "" : gallery.Count.ToString()), 8, y + 3, Ink);
            Button(new Rectangle(330, y - 1, 80, 18), loading ? "불러오는 중" : "새로고침", Color.White, LoadGallery, !loading);
            y += 22;
            if (gallery == null || gallery.Count == 0)
            {
                Card(new Rectangle(8, y, 402, 40), Panel);
                Text1(loading ? "펫 목록을 불러오고 있어요..." : gallery == null ? "새로고침을 눌러 펫 목록을 불러와요." : "아직 공유된 펫이 없어요. 첫 번째로 공유해 볼까요?", 16, y + 14, Ink2);
                return y + 48;
            }
            return FriendGrid(y, gallery, false);
        }

        Rectangle msgRect = Rectangle.Empty, nameRect = Rectangle.Empty;

        void PlaceBoxes()
        {
            Place(msgBox, tab == 3 && overlay == null ? msgRect : Rectangle.Empty);
            Place(nameBox, tab == 4 && overlay == null ? nameRect : Rectangle.Empty);
            Place(tokenBox, overlay == "token" ? tokenRect : Rectangle.Empty);
        }

        void Place(TextBox box, Rectangle r)
        {
            bool show = r != Rectangle.Empty && r.Y >= TOP && r.Bottom <= BOTTOM || (box == tokenBox && r != Rectangle.Empty);
            var b = new Rectangle(r.X * Z, r.Y * Z, r.Width * Z, r.Height * Z);
            if (show)
            {
                if (box.Bounds.Location != b.Location || box.Width != b.Width) { box.Location = b.Location; box.Width = b.Width; }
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

        Rectangle tokenRect = Rectangle.Empty;

        void DrawOverlay()
        {
            using (var b = new SolidBrush(Color.FromArgb(140, 60, 40, 80))) G.FillRectangle(b, 0, 0, LW, LH);
            var box = new Rectangle(40, 60, LW - 80, 200);
            Pixel.Box(G, box, Bg, Ink, 2);
            int x = box.X + 16, y = box.Y + 14;
            if (overlay == "device" && device != null)
            {
                Text1("GitHub 로그인", x, y, Ink); y += 22;
                Text1("열린 브라우저에 아래 코드를 넣어 주세요.", x, y, Ink2); y += 14;
                Text1("(코드는 이미 복사해 뒀어요. 붙여넣기만 하면 돼요!)", x, y, Ink2); y += 24;
                var code = new Rectangle(x, y, box.Width - 32, 40);
                Pixel.Box(G, code, Color.White, Ink, 1);
                using (var big = Pixel.Font(22)) { int w = TextW(device.User, big); Text1(device.User, code.X + (code.Width - w) / 2, code.Y + 9, Ink, big); }
                y += 52;
                Text1("승인하면 자동으로 로그인돼요" + new string('.', anim % 4), x, y, Ink); y += 22;
                Button(new Rectangle(x, y, 120, 22), "다시 열기", Sky, () => { try { Clipboard.SetText(device.User); } catch { } Open(device.Uri); });
                Button(new Rectangle(box.Right - 16 - 90, y, 90, 22), "취소", Gray, () => { cancelLogin = true; overlay = null; });
            }
            else if (overlay == "token")
            {
                Text1("GitHub 로그인 (토큰)", x, y, Ink); y += 20;
                Text1("1. 아래 버튼으로 토큰 만들기 페이지를 열어요.", x, y, Ink2); y += 14;
                Text1("2. 맨 아래 'Generate token'을 누르고 토큰을 복사해요.", x, y, Ink2); y += 14;
                Text1("3. 여기에 붙여 넣고 로그인을 눌러요. (이 PC에만 암호화 저장)", x, y, Ink2); y += 20;
                Button(new Rectangle(x, y, 170, 22), "토큰 만들기 페이지 열기", Sky,
                    () => Open("https://github.com/settings/tokens/new?scopes=public_repo&description=MonggleNyang"));
                y += 30;
                tokenRect = new Rectangle(x, y, box.Width - 32, 18);
                Pixel.Box(G, new Rectangle(tokenRect.X - 1, tokenRect.Y - 1, tokenRect.Width + 2, tokenRect.Height + 2), Color.White, Ink, 1);
                y += 30;
                Button(new Rectangle(x, y, 120, 22), busy ? "확인 중..." : "로그인", Pink, () => { var t = tokenBox.Text.Trim(); if (t.Length > 10) FinishLogin(t); }, !busy);
                Button(new Rectangle(box.Right - 16 - 90, y, 90, 22), "취소", Gray, () => { overlay = null; });
                PlaceBoxes();
            }
            else if (overlay == "shared")
            {
                Text1("공유 완료!", x, y, Ink); y += 22;
                Pixel.DrawPet(G, game.Look, Frame.Of(Pose.Jump, Eyes.Happy), false, box.Right - 110, box.Y + 20, 3);
                Text1(game.PetName + "를 펫 목록에 보냈어요.", x, y, Ink2); y += 14;
                Text1(string.Equals(game.GitHubLogin, GitHub.Owner, StringComparison.OrdinalIgnoreCase)
                    ? "바로 목록에 올라갔어요!" : "주인이 확인하면 목록에 올라가요.", x, y, Ink2);
                y += 60;
                Button(new Rectangle(x, y, 120, 22), "올라간 곳 보기", Sky, () => Open(sharedUrl));
                Button(new Rectangle(x + 126, y, 90, 22), "좋아요!", Pink, () => { overlay = null; });
            }
            else overlay = null;
            Text1(Fit(status, box.Width - 32), x, box.Bottom - 18, Ink2);
        }

        // ---------------- 설정 ----------------
        int DrawSettings(int y)
        {
            int x = 8, lx = 96;
            Row(ref y, "펫 이름");
            nameRect = new Rectangle(lx, y - 20, 140, 18);
            Pixel.Box(G, new Rectangle(nameRect.X - 1, nameRect.Y - 1, nameRect.Width + 2, nameRect.Height + 2), Color.White, Ink, 1);
            Button(new Rectangle(lx + 148, y - 21, 60, 20), "바꾸기", Mint, () =>
            {
                var n = nameBox.Text.Trim();
                if (n.Length == 0) return;
                game.PetName = n;
                game.SaveSoon();
                game.Raise();
                Text = "몽글냥 - " + n + " 돌보기";
                Status("이름을 " + n + "(으)로 바꿨어요!");
            });

            Row(ref y, "난이도");
            string[] ds = { "easy", "normal", "hard" };
            for (int i = 0; i < 3; i++)
            {
                string d = ds[i];
                Button(new Rectangle(lx + i * 66, y - 21, 62, 20), GameState.DifficultyName(d), game.Difficulty == d ? Pink : Color.White,
                    () => { game.Difficulty = d; game.SaveSoon(); game.Raise(); Status("난이도: " + GameState.DifficultyName(d)); }, true,
                    d == "easy" ? "수치가 천천히 줄어요" : d == "hard" ? "수치가 빨리 줄어요. 다마고치 고수용!" : "적당한 속도로 줄어요");
            }

            Row(ref y, "효과음");
            Button(new Rectangle(lx, y - 21, 62, 20), game.SoundOn ? "켜짐" : "꺼짐", game.SoundOn ? Mint : Gray, () => { game.SoundOn = !game.SoundOn; game.SaveSoon(); });
            Button(new Rectangle(lx + 70, y - 21, 22, 20), "-", Color.White, () => { game.Volume = Math.Max(0, game.Volume - 10); game.SaveSoon(); Sound.Play("meow"); });
            TextC(game.Volume.ToString(), new Rectangle(lx + 94, y - 21, 30, 20), Ink);
            Button(new Rectangle(lx + 126, y - 21, 22, 20), "+", Color.White, () => { game.Volume = Math.Min(100, game.Volume + 10); game.SaveSoon(); Sound.Play("meow"); });
            Button(new Rectangle(lx + 156, y - 21, 60, 20), "들어보기", Sky, () => Sound.Play("meow"));

            Row(ref y, "펫 크기");
            string[] sz = { "작게", "보통", "크게", "왕큼" };
            for (int i = 0; i < 4; i++)
            {
                int s = i + 2;
                Button(new Rectangle(lx + i * 50, y - 21, 46, 20), sz[i], game.Scale == s ? Pink : Color.White,
                    () => { game.Scale = s; game.SaveSoon(); Program.RescalePets(); });
            }

            Row(ref y, "자동 시작");
            Button(new Rectangle(lx, y - 21, 62, 20), game.AutoStart ? "켜짐" : "꺼짐", game.AutoStart ? Mint : Gray,
                () => { game.AutoStart = !game.AutoStart; AutoStart.Apply(game.AutoStart); game.SaveSoon(); }, true, "컴퓨터를 켜면 몽글냥이 자동으로 나와요");

            Row(ref y, "GitHub");
            if (game.GitHubTokenProtected != "")
            {
                Text1(game.GitHubLogin, lx, y - 17, Ink);
                Button(new Rectangle(lx + 120, y - 21, 70, 20), "로그아웃", Color.White, () => { game.GitHubToken = ""; game.GitHubLogin = ""; Status("로그아웃했어요."); });
            }
            else Button(new Rectangle(lx, y - 21, 90, 20), "로그인", Lilac, () => { ShowTab(3); StartLogin(); });

            Row(ref y, "기타");
            Button(new Rectangle(lx, y - 21, 100, 20), "저장 폴더 열기", Color.White, () => Open(GameState.Dir));
            Button(new Rectangle(lx + 106, y - 21, 90, 20), "저장소 보기", Color.White, () => Open(GitHub.RepoUrl));
            Button(new Rectangle(lx + 202, y - 21, 70, 20), "끄기", Gray, Program.Quit, true, "몽글냥을 완전히 꺼요 (트레이 아이콘도 사라져요)");

            y += 6;
            Text1("몽글냥 v" + Program.Version + " · 그림, 소리, 코드 모두 몽글냥 직접 제작", x, y, Ink2);
            Text1("글꼴: 갈무리 (SIL Open Font License)", x, y + 14, Ink2);
            return y + 30;
        }

        void Row(ref int y, string label)
        {
            Text1(label, 12, y + 4, Ink);
            using (var b = new SolidBrush(Color.FromArgb(240, 226, 214))) G.FillRectangle(b, 8, y + 24, 400, 1);
            y += 30;
        }

        static void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }
}
