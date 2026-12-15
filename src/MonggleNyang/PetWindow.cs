using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace MonggleNyang
{
    /// <summary>
    /// 바탕화면 위를 돌아다니는 펫 창. 투명한 창 위에 고양이와 말풍선, 하트 같은 효과를 그려요.
    /// 고양이가 아닌 투명한 부분은 클릭이 그대로 뒤로 통과해요.
    /// </summary>
    public sealed class PetWindow : Form
    {
        enum St { Idle, Walk, Sit, Nap, Sleep, Drag, Fall, React, Eat, Play, Rod, Bath, Perk, Grumpy, Leave }
        enum Fx { Heart, Note, Bang, Sparkle, Bubble, Coin, Zz, Yarn, Crumb }

        sealed class Particle
        {
            public Fx Kind;
            public double X, Y, Vx, Vy; // 펫 발 기준 상대 좌표 (화면 픽셀)
            public int Life, Max;
        }

        static readonly HashSet<IntPtr> petHandles = new HashSet<IntPtr>();
        static readonly Color Key = Color.FromArgb(255, 0, 255);
        static readonly Random rnd = new Random();

        readonly GameState game;
        readonly FriendPet visitor;
        Look look;
        int S, SW, Wn, Hn, fontPx;
        Font bubbleFont;

        // 위치: px = 발 가운데 x, py = 발바닥 y (화면 좌표)
        double px, py, vx, vy;
        bool left;
        St st = St.Fall;
        int stTicks, stLen, tick;
        string reactKind = "";
        IntPtr standOn = IntPtr.Zero;
        Native.RECT standRect;

        // 드래그
        bool pressed;
        Point pressPt;
        double grabDx, grabDy;
        readonly Queue<PointF> dragHist = new Queue<PointF>();

        // 클릭 연타 감지
        readonly Queue<DateTime> clicks = new Queue<DateTime>();

        // 말풍선
        string bubble = "";
        int bubbleTicks, bubbleAge;
        bool bubbleCoin;

        readonly List<Particle> parts = new List<Particle>();
        double ballX; int ballBounce;     // 털실 공 (화면 x)
        int blink, sadTimer = 400 + rnd.Next(800);
        bool hiddenForFullscreen;

        readonly Timer timer = new Timer();
        readonly uint[] pix = new uint[Renderer.W * Renderer.H];
        readonly Bitmap sprite = new Bitmap(Renderer.W, Renderer.H, PixelFormat.Format32bppArgb);
        static readonly Dictionary<string[], Bitmap> fxCache = new Dictionary<string[], Bitmap>();
        int lastSig;

        public bool IsVisitor { get { return visitor != null; } }
        readonly int visitStay = 20 * 60 * 4 + rnd.Next(20 * 120);

        public PetWindow(GameState game, FriendPet visitor = null)
        {
            this.game = game;
            this.visitor = visitor;
            look = visitor != null ? visitor.Look : game.Look;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Key;
            TransparencyKey = Key;
            DoubleBuffered = true;
            Text = visitor != null ? visitor.Name : game.PetName;
            ApplyScale();

            var wa = Screen.PrimaryScreen.WorkingArea;
            bool fromLeft = rnd.Next(2) == 0;
            px = visitor != null ? (fromLeft ? wa.Left + SW : wa.Right - SW) : wa.Left + wa.Width * (0.3 + rnd.NextDouble() * 0.4);
            py = visitor != null ? wa.Bottom : wa.Top + 40;
            left = visitor != null && !fromLeft;
            if (visitor != null) { Go(St.Walk, 99999); Say("안녕! 나는 " + visitor.Name + "다옹", false); }
            else Go(St.Fall, 0);
            Place();

            timer.Interval = 50;
            timer.Tick += (s, e) => Step();

            if (visitor == null)
            {
                game.Say += OnSay;
                game.Action += OnAction;
                game.Changed += OnChanged;
                if (game.Asleep) Go(St.Sleep, 0);
            }
            ContextMenuStrip = BuildMenu();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            petHandles.Add(Handle);
            if (visitor == null) Notifications.Attach(this);
            timer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            petHandles.Remove(Handle);
            if (visitor == null)
            {
                Notifications.Detach(this);
                game.Say -= OnSay;
                game.Action -= OnAction;
                game.Changed -= OnChanged;
            }
            sprite.Dispose();
            if (bubbleFont != null) bubbleFont.Dispose();
            base.OnFormClosed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (visitor == null && Notifications.IsShellFlash(ref m)) Perk();
            base.WndProc(ref m);
        }

        public void ApplyScale()
        {
            float dpi;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            S = Math.Max(1, (int)Math.Round(game.Scale * dpi));
            SW = Renderer.W * S;
            fontPx = 11 * Math.Max(1, (int)Math.Round(dpi));
            Wn = Math.Max(SW + 120, fontPx * 22);
            Hn = SW + fontPx * 4;
            if (bubbleFont != null) bubbleFont.Dispose();
            bubbleFont = Pixel.Font(fontPx);
            Size = new Size(Wn, Hn);
            lastSig = 0;
            Invalidate();
        }

        public void RefreshLook()
        {
            look = visitor != null ? visitor.Look : game.Look;
            lastSig = 0;
            Invalidate();
        }

        // ================= 메뉴 =================
        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip();
            if (visitor != null)
            {
                m.Items.Add("쓰다듬기", null, (s, e) => Click1());
                m.Items.Add("집에 보내기", null, (s, e) => SendHome());
                return m;
            }
            m.Items.Add("돌보기 창 열기", null, (s, e) => Program.OpenCare(0));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("밥 주기 (사료)", null, (s, e) => game.Feed("kibble"));
            m.Items.Add("털실 공 놀이", null, (s, e) => game.Play("ball"));
            m.Items.Add("씻기기", null, (s, e) => game.Bath());
            var sleep = new ToolStripMenuItem("재우기");
            sleep.Click += (s, e) => game.ToggleSleep();
            m.Items.Add(sleep);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("옷장 / 상점", null, (s, e) => Program.OpenCare(1));
            m.Items.Add("친구 펫 구경", null, (s, e) => Program.OpenCare(3));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("잠깐 숨기기", null, (s, e) => Program.HidePet());
            m.Items.Add("몽글냥 끄기", null, (s, e) => Program.Quit());
            m.Opening += (s, e) => sleep.Text = game.Asleep ? "깨우기" : "재우기";
            return m;
        }

        // ================= 게임 이벤트 =================
        void OnSay(string text, bool coin)
        {
            if (IsDisposed) return;
            Say(text, coin);
            if (coin) { Sound.Play("coin"); Emit(Fx.Coin, 1); }
        }

        void OnChanged()
        {
            if (IsDisposed) return;
            if (look != game.Look) look = game.Look;
            lastSig = 0;
        }

        void OnAction(string a)
        {
            if (IsDisposed) return;
            switch (a)
            {
                case "feed": Go(St.Eat, 70); Sound.Play("eat"); break;
                case "play": ballX = px + (left ? -1 : 1) * SW * 0.8; Go(St.Play, 160); Sound.Play("meow2"); break;
                case "play-rod": Go(St.Rod, 140); Sound.Play("meow2"); break;
                case "bath": Go(St.Bath, 110); Sound.Play("bath"); break;
                case "sleep": Go(St.Sleep, 0); break;
                case "wake": Go(St.Idle, 40); Sound.Play("meow"); break;
                case "dress": Emit(Fx.Sparkle, 4); Sound.Play("buy"); break;
            }
        }

        public void Say(string text, bool coin)
        {
            bubble = text;
            bubbleCoin = coin;
            bubbleAge = 0;
            bubbleTicks = 36 + text.Length * 4;
        }

        /// <summary>알림이 오면 귀 쫑긋!</summary>
        public void Perk()
        {
            if (st == St.Drag || st == St.Fall || hiddenForFullscreen) return;
            bool wasSleeping = st == St.Sleep || st == St.Nap;
            Go(St.Perk, 45);
            Emit(Fx.Bang, 1);
            Sound.Play("perk");
            Say(wasSleeping ? "앗! 알림이다옹?!" : "알림 왔다옹!", false);
        }

        bool leaving;

        public void SendHome()
        {
            if (leaving) return;
            leaving = true;
            Say("또 놀러올게옹!", false);
            Sound.Play("meow2");
            left = px < (Screen.FromPoint(new Point((int)px, (int)py - 10)).WorkingArea.Left + Screen.FromPoint(new Point((int)px, (int)py - 10)).WorkingArea.Right) / 2.0;
            if (OnGround) Go(St.Leave, 99999);
        }

        // ================= 마우스 =================
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            pressPt = Cursor.Position;
            grabDx = Cursor.Position.X - px;
            grabDy = Cursor.Position.Y - py;
            dragHist.Clear();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressed) return;
            var c = Cursor.Position;
            if (st != St.Drag && (Math.Abs(c.X - pressPt.X) > 4 || Math.Abs(c.Y - pressPt.Y) > 4))
            {
                Go(St.Drag, 0);
                standOn = IntPtr.Zero;
                Sound.Play("meow2");
                if (visitor == null && game.Asleep) game.ToggleSleep();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !pressed) return;
            pressed = false;
            if (st == St.Drag)
            {
                // 던지기: 마지막 움직임 속도를 물려받아요
                PointF first = PointF.Empty, last = PointF.Empty; int n = 0;
                foreach (var p in dragHist) { if (n == 0) first = p; last = p; n++; }
                vx = n > 1 ? (last.X - first.X) / (n - 1) : 0;
                vy = n > 1 ? (last.Y - first.Y) / (n - 1) : 0;
                vx = Math.Max(-40, Math.Min(40, vx));
                vy = Math.Max(-40, Math.Min(30, vy));
                Go(St.Fall, 0);
            }
            else Click1();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && visitor == null) Program.OpenCare(0);
        }

        void Click1()
        {
            var now = DateTime.Now;
            clicks.Enqueue(now);
            while (clicks.Count > 0 && (now - clicks.Peek()).TotalSeconds > 3) clicks.Dequeue();

            if (st == St.Sleep)
            {
                Say("음냐음냐... zZ", false);
                return;
            }
            if (leaving || st == St.Fall || st == St.Drag) return;
            if (clicks.Count >= 7)
            {
                clicks.Clear();
                Go(St.Grumpy, 50);
                Sound.Play("sad");
                Say("그만 만져옹! >_<", false);
                return;
            }
            if (visitor == null) game.Pet();

            string[] kinds = { "heart", "meow", "jump", "purr", "spin", "curious", "roll" };
            reactKind = kinds[rnd.Next(kinds.Length)];
            if (reactKind == "jump" && st == St.Fall) reactKind = "heart";
            switch (reactKind)
            {
                case "heart":
                    Go(St.React, 30); Emit(Fx.Heart, 3); Sound.Play("pop");
                    break;
                case "meow":
                    Go(St.React, 28); Sound.Play(rnd.Next(2) == 0 ? "meow" : "meow2");
                    Say(new[] { "야옹!", "냐앙~", "먀!", "냥냥!", "미야옹~" }[rnd.Next(5)], false);
                    break;
                case "jump":
                    Go(St.React, 26); vy = JumpV(SW * 0.7); Sound.Play("jump"); Emit(Fx.Heart, 1);
                    break;
                case "purr":
                    Go(St.React, 45); Emit(Fx.Note, 2); Sound.Play("purr");
                    Say("골골골~", false);
                    break;
                case "spin":
                    Go(St.React, 24); Sound.Play("pop");
                    break;
                case "curious":
                    Go(St.React, 30); Emit(Fx.Bang, 1); Sound.Play("perk");
                    Say(new[] { "뭐냥?", "불렀냥?", "놀아줄거냥?" }[rnd.Next(3)], false);
                    break;
                case "roll":
                    Go(St.React, 36); Emit(Fx.Sparkle, 2); Sound.Play("meow2");
                    Say("쓰담쓰담 좋아옹~", false);
                    break;
            }
        }

        // ================= 상태 =================
        void Go(St s, int len)
        {
            st = s;
            stTicks = 0;
            stLen = len;
        }

        bool OnGround { get { return st != St.Fall && st != St.Drag; } }

        void NextIdle()
        {
            if (visitor == null && game.Asleep) { Go(St.Sleep, 0); return; }
            if (visitor == null && game.Energy < 15) { game.ToggleSleep(); return; }
            int r = rnd.Next(100);
            bool sad = visitor == null && game.IsSad;
            if (r < (sad ? 25 : 45)) { left = rnd.Next(3) == 0 ? !left : left; Go(St.Walk, 60 + rnd.Next(160)); }
            else if (r < 65) Go(St.Idle, 40 + rnd.Next(100));
            else if (r < 92) Go(St.Sit, 80 + rnd.Next(200));
            else Go(St.Nap, 300 + rnd.Next(500));
        }

        void Step()
        {
            tick++;
            stTicks++;

            if (tick % 20 == 0) CheckFullscreen();
            // 놀러 온 친구는 4~6분 뒤 집에 가요
            if (visitor != null && tick == visitStay) SendHome();
            if (hiddenForFullscreen) return;
            if (tick % 200 == 0) Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);

            var wa = Screen.FromPoint(new Point((int)px, (int)py - 10)).WorkingArea;
            double speed = Math.Max(1, S * 0.5);

            // ---- 바닥 / 창 위 확인 ----
            if (OnGround && vy == 0)
            {
                if (standOn != IntPtr.Zero)
                {
                    Native.RECT r;
                    if (!Native.IsWindow(standOn) || !Native.IsWindowVisible(standOn) || Native.IsIconic(standOn) ||
                        Native.IsZoomed(standOn) || !Native.GetWindowRect(standOn, out r))
                    { Fall(); }
                    else
                    {
                        // 창이 움직이면 같이 따라가요
                        px += r.Left - standRect.Left;
                        py = r.Top;
                        standRect = r;
                        if (px < r.Left + 4 || px > r.Right - 4 || r.Top <= wa.Top) Fall();
                    }
                }
                else if (Math.Abs(py - wa.Bottom) > 1)
                {
                    if (py < wa.Bottom) Fall(); else py = wa.Bottom;
                }
            }

            // ---- 상태별 행동 ----
            switch (st)
            {
                case St.Idle:
                case St.Sit:
                    if (stTicks > stLen) NextIdle();
                    break;
                case St.Nap:
                    if (stTicks % 40 == 0) Emit(Fx.Zz, 1);
                    if (stTicks > stLen) { Go(St.Sit, 40); }
                    break;
                case St.Sleep:
                    if (stTicks % 40 == 0) Emit(Fx.Zz, 1);
                    if (visitor == null && !game.Asleep) Go(St.Idle, 40);
                    break;
                case St.Walk:
                    {
                        double sp = speed * ((visitor == null && game.IsSad) ? 0.6 : 1);
                        px += left ? -sp : sp;
                        double lo, hi;
                        WalkBounds(wa, out lo, out hi);
                        if (px < lo || px > hi)
                        {
                            px = Math.Max(lo, Math.Min(hi, px));
                            if (standOn != IntPtr.Zero && rnd.Next(100) < 30)
                            {
                                // 창 끝에서 뛰어내리기!
                                px += left ? -SW * 0.3 : SW * 0.3;
                                vx = left ? -4 : 4; vy = JumpV(SW * 0.25);
                                Sound.Play("jump");
                                Fall();
                            }
                            else left = !left;
                        }
                        if (stTicks > stLen) NextIdle();
                    }
                    break;
                case St.Leave:
                    px += left ? -speed * 1.3 : speed * 1.3;
                    if (px < wa.Left - SW / 2 || px > wa.Right + SW / 2) { Close(); return; }
                    break;
                case St.React:
                    if (reactKind == "spin" && stTicks % 6 == 0) left = !left;
                    if (stTicks > stLen) Go(St.Idle, 30);
                    break;
                case St.Perk:
                case St.Grumpy:
                    if (st == St.Grumpy && stTicks > 20) { px += left ? -speed * 2 : speed * 2; double lo, hi; WalkBounds(wa, out lo, out hi); px = Math.Max(lo, Math.Min(hi, px)); }
                    if (stTicks > stLen) Go(St.Idle, 30);
                    break;
                case St.Eat:
                    if (stTicks % 12 == 0) Emit(Fx.Crumb, 2);
                    if (stTicks == stLen - 10) Emit(Fx.Heart, 2);
                    if (stTicks > stLen) Go(St.Sit, 60);
                    break;
                case St.Bath:
                    if (stTicks < 75 && stTicks % 5 == 0) Emit(Fx.Bubble, 1);
                    if (stTicks == 80) { Emit(Fx.Sparkle, 4); Say("뽀송뽀송해졌다옹!", false); Sound.Play("meow"); }
                    if (stTicks > stLen) Go(St.Idle, 30);
                    break;
                case St.Play:
                    {
                        double d = ballX - px;
                        if (Math.Abs(d) > SW * 0.35) { left = d < 0; px += left ? -speed * 2.2 : speed * 2.2; }
                        else if (stTicks % 2 == 0)
                        {
                            // 공 차기
                            double lo, hi; WalkBounds(wa, out lo, out hi);
                            ballX = px + (rnd.Next(2) == 0 ? -1 : 1) * SW * (0.6 + rnd.NextDouble() * 0.5);
                            ballX = Math.Max(lo, Math.Min(hi, ballX));
                            ballBounce = 8;
                            if (vy == 0 && rnd.Next(2) == 0) vy = JumpV(SW * 0.35);
                            Sound.Play("pop");
                            Emit(Fx.Heart, 1);
                        }
                        if (ballBounce > 0) ballBounce--;
                        if (stTicks > stLen) { Go(St.Sit, 50); Say("재밌었다옹!", false); }
                    }
                    break;
                case St.Rod:
                    if (stTicks % 22 == 0) { vy = JumpV(SW * 0.8); Sound.Play("jump"); }
                    if (stTicks % 22 == 11) left = !left;
                    if (stTicks > stLen) { Go(St.Sit, 50); Say("잡았다옹!", false); Emit(Fx.Heart, 3); }
                    break;
                case St.Drag:
                    {
                        var c = Cursor.Position;
                        px = c.X - grabDx;
                        py = c.Y - grabDy;
                        dragHist.Enqueue(new PointF(c.X, c.Y));
                        while (dragHist.Count > 4) dragHist.Dequeue();
                        if (!pressed && (MouseButtons & MouseButtons.Left) == 0) Go(St.Fall, 0);
                    }
                    break;
                case St.Fall:
                    StepFall(wa);
                    break;
            }

            // 점프 (땅에서의 수직 운동)
            if (OnGround && vy != 0) StepJump();

            // 배고프거나 심심하면 가끔 칭얼대요
            if (visitor == null && OnGround && st != St.Sleep && --sadTimer <= 0)
            {
                sadTimer = 1200 + rnd.Next(1200);
                string w = game.Hunger < 25 ? "배고파옹..." : game.Fun < 25 ? "심심해옹..." : game.Clean < 25 ? "찝찝해옹..." : game.Energy < 25 ? "졸려옹..." : null;
                if (w != null) { Say(w, false); Sound.Play("sad"); }
            }

            if (blink > 0) blink--; else if (rnd.Next(70) == 0) blink = 3;
            if (bubbleTicks > 0) { bubbleTicks--; bubbleAge++; }
            StepParticles();
            Place();

            int sig = Signature();
            if (sig != lastSig || parts.Count > 0 || st == St.Play || st == St.Rod || st == St.Bath)
            {
                lastSig = sig;
                Invalidate();
            }
        }

        void WalkBounds(Rectangle wa, out double lo, out double hi)
        {
            if (standOn != IntPtr.Zero)
            {
                lo = Math.Max(standRect.Left + SW * 0.3, wa.Left + SW * 0.3);
                hi = Math.Min(standRect.Right - SW * 0.3, wa.Right - SW * 0.3);
                if (lo > hi) { lo = hi = (standRect.Left + standRect.Right) / 2.0; }
            }
            else { lo = wa.Left + SW * 0.4; hi = wa.Right - SW * 0.4; }
        }

        void Fall()
        {
            standOn = IntPtr.Zero;
            if (vy == 0) vy = 1;
            Go(St.Fall, 0);
        }

        // 중력 (화면 픽셀/틱²). 떨어질 때는 빠르게, 제자리 점프는 통통 튀게.
        const double FallG = 11, FallMax = 120, JumpG = 4;

        /// <summary>높이 h만큼 뛰어오르는 처음 속도.</summary>
        static double JumpV(double h) { return -Math.Sqrt(2 * JumpG * h); }

        void StepJump()
        {
            vy += JumpG;
            double ny = py + vy;
            double ground = standOn != IntPtr.Zero ? standRect.Top : Screen.FromPoint(new Point((int)px, (int)py - 10)).WorkingArea.Bottom;
            if (ny >= ground) { py = ground; vy = 0; }
            else py = ny;
        }

        void StepFall(Rectangle wa)
        {
            vy += vy < 0 ? JumpG : FallG;
            if (vy > FallMax) vy = FallMax;
            px += vx;
            vx *= 0.97;
            // 화면 양옆에서 튕겨요
            var all = SystemInformation.VirtualScreen;
            if (px < all.Left + SW * 0.4) { px = all.Left + SW * 0.4; vx = -vx * 0.5; }
            if (px > all.Right - SW * 0.4) { px = all.Right - SW * 0.4; vx = -vx * 0.5; }
            if (py < all.Top + 10 && vy < 0) vy = 0;

            double ny = py + vy;
            double landY = wa.Bottom;
            IntPtr landOn = IntPtr.Zero;
            Native.RECT landRect = new Native.RECT();
            if (vy > 0)
            {
                foreach (var p in Platforms.Get(petHandles, wa))
                {
                    if (px < p.Rect.Left + 6 || px > p.Rect.Right - 6) continue;
                    if (py <= p.Rect.Top && ny >= p.Rect.Top && p.Rect.Top < landY && Platforms.Visible(p, (int)px, petHandles))
                    {
                        landY = p.Rect.Top; landOn = p.Hwnd; landRect = p.Rect;
                    }
                }
            }
            if (ny >= landY)
            {
                bool hard = vy > 70;
                py = landY;
                vy = 0; vx = 0;
                standOn = landOn;
                standRect = landRect;
                if (hard)
                {
                    reactKind = "land";
                    Go(St.React, 22);
                    Sound.Play("thud");
                    Say(new[] { "쿵!", "아야옹...", "휴, 살았다옹" }[rnd.Next(3)], false);
                }
                else Go(St.Idle, 20);
                if (visitor == null && game.Asleep) Go(St.Sleep, 0);
                if (leaving) Go(St.Leave, 99999);
            }
            else py = ny;
        }

        void CheckFullscreen()
        {
            // 게임이나 영상이 전체 화면이면 잠깐 숨어 있어요
            var fg = Native.GetForegroundWindow();
            bool full = false;
            if (fg != IntPtr.Zero && !petHandles.Contains(fg))
            {
                string cls = Native.ClassOf(fg);
                if (cls != "Progman" && cls != "WorkerW" && cls != "Shell_TrayWnd")
                {
                    Native.RECT r;
                    if (Native.GetWindowRect(fg, out r))
                    {
                        var sb = Screen.FromHandle(fg).Bounds;
                        full = r.Left <= sb.Left && r.Top <= sb.Top && r.Right >= sb.Right && r.Bottom >= sb.Bottom;
                    }
                }
            }
            if (full != hiddenForFullscreen)
            {
                hiddenForFullscreen = full;
                if (full) Hide(); else if (!Program.PetHidden) Show();
                timer.Interval = full ? 500 : 50;
            }
        }

        void Place()
        {
            int x = (int)Math.Round(px - Wn / 2.0);
            int y = (int)Math.Round(py - Hn);
            if (Left != x || Top != y) Location = new Point(x, y);
        }

        // ================= 효과 =================
        void Emit(Fx kind, int n)
        {
            for (int i = 0; i < n; i++)
            {
                var p = new Particle { Kind = kind, Max = 30 };
                double headX = (left ? -5 : 5) * S;
                switch (kind)
                {
                    case Fx.Heart: case Fx.Note:
                        p.X = headX + (rnd.NextDouble() - 0.5) * SW * 0.6; p.Y = -SW * 0.8; p.Vx = (rnd.NextDouble() - 0.5) * 1.2; p.Vy = -1.2 - rnd.NextDouble(); p.Max = 28 + rnd.Next(10); break;
                    case Fx.Bang:
                        p.X = headX; p.Y = -SW * 1.0; p.Max = 30; break;
                    case Fx.Sparkle:
                        p.X = (rnd.NextDouble() - 0.5) * SW; p.Y = -rnd.NextDouble() * SW * 0.9; p.Max = 18 + rnd.Next(10); break;
                    case Fx.Bubble:
                        p.X = (rnd.NextDouble() - 0.5) * SW * 0.9; p.Y = -rnd.NextDouble() * SW * 0.7; p.Vy = -0.8; p.Vx = (rnd.NextDouble() - 0.5); p.Max = 25; break;
                    case Fx.Coin:
                        p.X = headX; p.Y = -SW * 0.9; p.Vy = -1.5; p.Max = 30; break;
                    case Fx.Zz:
                        p.X = headX + 3 * S; p.Y = -SW * 0.45; p.Vx = 0.6; p.Vy = -0.7; p.Max = 40; break;
                    case Fx.Crumb:
                        p.X = (left ? -10 : 10) * S; p.Y = -5 * S; p.Vx = (rnd.NextDouble() - 0.5) * 3; p.Vy = -2; p.Max = 12; break;
                }
                p.Life = p.Max;
                parts.Add(p);
            }
        }

        void StepParticles()
        {
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var p = parts[i];
                p.X += p.Vx; p.Y += p.Vy;
                if (p.Kind == Fx.Crumb) p.Vy += 0.4;
                if (--p.Life <= 0) parts.RemoveAt(i);
            }
        }

        // ================= 그리기 =================
        Frame CurrentFrame()
        {
            var f = Frame.Of(Pose.Stand);
            f.Tail = (tick / 8) % 2;
            bool sad = visitor == null && game.IsSad;
            if (sad) { f.Eyes = Eyes.Sad; f.Ears = Ears.Down; }
            switch (st)
            {
                case St.Walk: case St.Leave:
                    f.Pose = Pose.Walk; f.Leg = (tick / 3) % 4; break;
                case St.Sit: f.Pose = Pose.Sit; f.Tail = (tick / 14) % 2; break;
                case St.Nap: case St.Sleep:
                    f.Pose = Pose.Loaf; f.Eyes = Eyes.Closed; f.Ears = Ears.Normal; f.Tail = (tick / 25) % 2; break;
                case St.Drag: f.Pose = Pose.Dangle; f.Eyes = Eyes.Sparkle; f.Mouth = Mouth.Small; f.Ears = Ears.Normal; f.Tail = (tick / 4) % 2; break;
                case St.Fall: f.Pose = vy < 0 ? Pose.Jump : Pose.Fall; f.Eyes = Eyes.Sparkle; f.Mouth = Mouth.Open; break;
                case St.React:
                    switch (reactKind)
                    {
                        case "heart": f.Eyes = Eyes.Happy; f.Ears = Ears.Normal; break;
                        case "meow": f.Pose = Pose.Sit; f.Mouth = Mouth.Open; f.Eyes = Eyes.Happy; f.Ears = Ears.Normal; break;
                        case "jump": f.Pose = vy != 0 ? Pose.Jump : Pose.Stand; f.Eyes = Eyes.Happy; f.Ears = Ears.Normal; break;
                        case "purr": f.Pose = Pose.Sit; f.Eyes = Eyes.Closed; f.Tail = (tick / 5) % 2; f.Ears = Ears.Normal; break;
                        case "spin": f.Eyes = Eyes.Squeeze; f.Mouth = Mouth.Open; break;
                        case "curious": f.Ears = Ears.Perk; f.Eyes = Eyes.Sparkle; f.Mouth = Mouth.Small; break;
                        case "roll": f.Pose = (stTicks / 6) % 2 == 0 ? Pose.Loaf : Pose.Sit; f.Eyes = Eyes.Happy; f.Ears = Ears.Normal; break;
                        case "land": f.Pose = Pose.Loaf; f.Eyes = Eyes.Squeeze; f.Ears = Ears.Down; break;
                    }
                    break;
                case St.Perk: f.Pose = Pose.Sit; f.Ears = Ears.Perk; f.Eyes = Eyes.Sparkle; f.Mouth = Mouth.Small; break;
                case St.Grumpy: f.Eyes = Eyes.Squeeze; f.Ears = Ears.Down; f.Mouth = Mouth.Open; if (stTicks > 20) { f.Pose = Pose.Walk; f.Leg = (tick / 2) % 4; } break;
                case St.Eat: f.Pose = Pose.Eat; f.Bowl = true; f.Eyes = Eyes.Happy; f.Ears = Ears.Normal; f.Mouth = (stTicks / 5) % 2 == 0 ? Mouth.Open : Mouth.Cat; break;
                case St.Bath:
                    f.Pose = Pose.Sit; f.Ears = stTicks < 80 ? Ears.Down : Ears.Normal;
                    f.Eyes = stTicks < 80 ? Eyes.Squeeze : Eyes.Happy; f.Mouth = stTicks < 80 ? Mouth.Open : Mouth.Cat; break;
                case St.Play:
                    f.Pose = vy != 0 ? Pose.Jump : Pose.Walk; f.Leg = (tick / 2) % 4; f.Eyes = Eyes.Sparkle; f.Ears = Ears.Perk; break;
                case St.Rod:
                    f.Pose = vy != 0 ? Pose.Jump : Pose.Sit; f.Eyes = Eyes.Sparkle; f.Ears = Ears.Perk; f.Mouth = Mouth.Open; break;
            }
            if (blink > 0 && (f.Eyes == Eyes.Open || f.Eyes == Eyes.Sparkle || f.Eyes == Eyes.Sad)) f.Eyes = Eyes.Closed;
            return f;
        }

        int Signature()
        {
            var f = CurrentFrame();
            unchecked
            {
                int h = (int)f.Pose * 7 + (int)f.Eyes * 131 + (int)f.Ears * 1031 + (int)f.Mouth * 7919 + f.Leg * 31 + f.Tail * 17;
                h = h * 31 + (left ? 1 : 0) + (f.Bowl ? 2 : 0);
                h = h * 31 + (bubbleTicks > 0 ? bubble.GetHashCode() + Math.Min(bubbleAge, 60) : 0);
                return h == 0 ? 1 : h;
            }
        }

        static Bitmap FxBitmap(string[] rows)
        {
            Bitmap b;
            if (fxCache.TryGetValue(rows, out b)) return b;
            int w = 0; foreach (var r in rows) w = Math.Max(w, r.Length);
            b = new Bitmap(w, rows.Length, PixelFormat.Format32bppArgb);
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    uint c = Renderer.EffectColor(rows[y][x]);
                    if (c != 0) b.SetPixel(x, y, Color.FromArgb((int)c));
                }
            fxCache[rows] = b;
            return b;
        }

        void DrawFx(Graphics g, string[] rows, double cx, double cy, int scale)
        {
            var b = FxBitmap(rows);
            g.DrawImage(b, new Rectangle((int)(cx - b.Width * scale / 2.0), (int)(cy - b.Height * scale / 2.0), b.Width * scale, b.Height * scale));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Pixel.Crisp(g);
            var f = CurrentFrame();
            Renderer.Render(pix, look, f, left);
            Pixel.Blit(pix, sprite);

            int jitter = (st == St.Bath && stTicks > 80 && stTicks < 100) ? ((tick % 2) * 2 - 1) * S : 0;
            int sx = Wn / 2 - SW / 2 + jitter, sy = Hn - SW;
            g.DrawImage(sprite, new Rectangle(sx, sy, SW, SW));
            int fx0 = Wn / 2, fy0 = Hn; // 발 기준점
            int fs = Math.Max(2, S * 2 / 3);

            // 털실 공 / 낚싯대
            if (st == St.Play)
            {
                double bx = ballX - px + fx0;
                double by = fy0 - 4 * fs - (ballBounce > 0 ? Math.Sin(ballBounce / 8.0 * Math.PI) * 6 * fs : 0);
                if (bx > 0 && bx < Wn) DrawFx(g, Renderer.Yarn, bx, by, fs);
            }
            if (st == St.Rod)
            {
                double sway = Math.Sin(tick / 4.0) * SW * 0.25;
                int tx = (int)(fx0 + sway), ty = sy + S * 2;
                using (var pen = new Pen(Color.FromArgb(90, 70, 60), Math.Max(1, S / 2)))
                    g.DrawLine(pen, fx0 + (int)(sway * 0.3), 0, tx, ty);
                DrawFx(g, Renderer.Heart, tx, ty + 3 * fs, fs);
            }

            foreach (var p in parts)
            {
                string[] spr;
                switch (p.Kind)
                {
                    case Fx.Heart: spr = Renderer.Heart; break;
                    case Fx.Note: spr = Renderer.Note; break;
                    case Fx.Bang: spr = Renderer.Bang; break;
                    case Fx.Sparkle: spr = Renderer.Sparkle; break;
                    case Fx.Bubble: spr = Renderer.Bubble; break;
                    case Fx.Coin: spr = Renderer.Coin; break;
                    case Fx.Zz: spr = Renderer.Zz; break;
                    case Fx.Crumb: spr = Crumb; break;
                    default: continue;
                }
                DrawFx(g, spr, fx0 + p.X, fy0 + p.Y, fs);
            }

            if (bubbleTicks > 0 && bubble.Length > 0) DrawBubble(g, f);
        }

        static readonly string[] Crumb = { "y" };

        // 말풍선 색
        static readonly Color BubFill = Color.FromArgb(255, 244, 248);
        static readonly Color BubLine = Color.FromArgb(196, 98, 138);
        static readonly Color BubShade = Color.FromArgb(255, 210, 226);
        static readonly Color BubText = Color.FromArgb(122, 58, 92);
        static readonly Color BubShadow = Color.FromArgb(150, 80, 115);

        /// <summary>
        /// 분홍 도트 말풍선. 톡 튀어나오고, 글자가 한 글자씩 나타나요.
        /// </summary>
        void DrawBubble(Graphics g, Frame f)
        {
            int b = Math.Max(2, fontPx / 11 * 2);           // 도트 한 칸 크기
            var size = g.MeasureString(bubble, bubbleFont, 1000, StringFormat.GenericTypographic);
            int icon = 9 * (b / 2);                         // 하트/코인 아이콘 자리
            int tw = (int)Math.Ceiling(size.Width);
            int w = Math.Min(Wn - 3 * b, tw + icon + 7 * b);
            int h = fontPx + 6 * b;
            int headX = Wn / 2 + (left ? -5 : 5) * S;
            int headTop = Hn - SW + (f.Pose == Pose.Loaf ? 10 : 4) * S;
            int x = Math.Max(b, Math.Min(Wn - w - 2 * b, headX - w / 2));
            int y = Math.Max(0, headTop - h - 4 * b);
            // 톡! 튀어나오는 움직임
            int[] pop = { 5, 3, -2, -1, 0 };
            if (bubbleAge < pop.Length) y += pop[bubbleAge] * b / 2;
            if (bubbleTicks < 4) y += (4 - bubbleTicks) * b / 2;
            y = Math.Max(0, y);

            using (var line = new SolidBrush(BubLine))
            using (var fill = new SolidBrush(BubFill))
            using (var shade = new SolidBrush(BubShade))
            using (var shadow = new SolidBrush(BubShadow))
            using (var white = new SolidBrush(Color.White))
            {
                // 그림자 (오른쪽 아래로 한 칸)
                Round(g, shadow, x + b, y + b, w, h, b);
                // 테두리와 속
                Round(g, line, x, y, w, h, b);
                Round(g, fill, x + b, y + b, w - 2 * b, h - 2 * b, b);
                // 아래쪽 분홍 그늘, 위쪽 반짝임
                g.FillRectangle(shade, x + 2 * b, y + h - 2 * b, w - 4 * b, b);
                g.FillRectangle(white, x + 2 * b, y + b, Math.Min(3 * b, w - 4 * b), b);
                g.FillRectangle(white, x + 6 * b, y + b, b, b);

                // 꼬리 (머리 쪽을 가리키는 계단 세모)
                int tx = Math.Max(x + 3 * b, Math.Min(x + w - 5 * b, headX - b));
                g.FillRectangle(fill, tx, y + h - 2 * b, 3 * b, b);       // 테두리 뚫기
                g.FillRectangle(line, tx - b, y + h - b, b, b);
                g.FillRectangle(fill, tx, y + h - b, 3 * b, b);
                g.FillRectangle(line, tx + 3 * b, y + h - b, b, b);
                g.FillRectangle(line, tx, y + h, b, b);
                g.FillRectangle(fill, tx + b, y + h, 2 * b, b);
                g.FillRectangle(line, tx + 3 * b, y + h, b, b);
                g.FillRectangle(line, tx + b, y + h + b, b, b);
                g.FillRectangle(fill, tx + 2 * b, y + h + b, b, b);
                g.FillRectangle(line, tx + 3 * b, y + h + b, b, b);
                g.FillRectangle(line, tx + 2 * b, y + h + 2 * b, b, b);
                g.FillRectangle(shadow, tx + 3 * b, y + h + 2 * b, b, b);
            }

            // 아이콘: 코인이면 동전, 아니면 작은 하트 (콩닥콩닥)
            int ix = x + 3 * b, iy = y + h / 2;
            int isc = Math.Max(1, b / 2);
            if (bubbleCoin) DrawFx(g, Renderer.Coin, ix + 3 * isc, iy, isc + (bubbleAge / 4 % 2));
            else DrawFx(g, Renderer.Heart, ix + 3 * isc, iy + (bubbleAge / 5 % 2) * isc, isc);

            // 한 글자씩 나타나는 글자
            int shown = Math.Min(bubble.Length, bubbleAge + 1);
            string text = bubble.Substring(0, shown);
            using (var br = new SolidBrush(BubText))
                g.DrawString(text, bubbleFont, br, ix + icon - b / 2, y + (h - fontPx) / 2 + 1, StringFormat.GenericTypographic);
        }

        /// <summary>모서리를 한 칸 깎은 사각형.</summary>
        static void Round(Graphics g, Brush br, int x, int y, int w, int h, int b)
        {
            g.FillRectangle(br, x + b, y, w - 2 * b, h);
            g.FillRectangle(br, x, y + b, w, h - 2 * b);
        }
    }

    /// <summary>펫이 올라설 수 있는 창 목록.</summary>
    internal static class Platforms
    {
        public struct P { public IntPtr Hwnd; public Native.RECT Rect; }

        static readonly List<P> list = new List<P>();
        static readonly List<Native.RECT> above = new List<Native.RECT>();
        static readonly List<IntPtr> order = new List<IntPtr>();
        static DateTime last = DateTime.MinValue;
        static readonly string[] skip = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "NotifyIconOverflowWindow", "TaskListThumbnailWnd" };

        public static List<P> Get(HashSet<IntPtr> mine, Rectangle wa)
        {
            if ((DateTime.UtcNow - last).TotalMilliseconds < 250) return list;
            last = DateTime.UtcNow;
            list.Clear();
            above.Clear();
            order.Clear();
            Native.EnumWindows((h, l) =>
            {
                if (mine.Contains(h) || !Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
                int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return true;
                if (Native.GetWindowTextLength(h) == 0) return true;
                if (Array.IndexOf(skip, Native.ClassOf(h)) >= 0) return true;
                if (Native.IsCloaked(h)) return true;
                Native.RECT r;
                if (!Native.GetWindowRect(h, out r)) return true;
                if (r.Right - r.Left < 100 || r.Bottom - r.Top < 40) return true;
                order.Add(h);
                above.Add(r);
                if (Native.IsZoomed(h)) return true;
                // 보이지 않는 테두리만큼 안쪽으로
                r.Left += 8; r.Right -= 8;
                list.Add(new P { Hwnd = h, Rect = r });
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>창 윗변의 그 지점이 다른 창에 가려져 있지 않은지 확인해요.</summary>
        public static bool Visible(P p, int x, HashSet<IntPtr> mine)
        {
            int y = p.Rect.Top + 2;
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i] == p.Hwnd) return true;
                var r = above[i];
                if (x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom) return false;
            }
            return true;
        }
    }
}
