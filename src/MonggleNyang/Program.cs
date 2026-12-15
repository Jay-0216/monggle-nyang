using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MonggleNyang
{
    internal static class Program
    {
        public const string Version = "1.0.0";

        public static GameState Game;
        public static PetWindow MainPet;
        public static bool PetHidden;
        static CareForm care;
        static NotifyIcon tray;
        static readonly List<PetWindow> visitors = new List<PetWindow>();
        static System.Windows.Forms.Timer clock;
        static int clockTicks;

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--shots") { Shots(args[1]); return; }
            bool created;
            using (var mutex = new Mutex(true, "MonggleNyang_SingleInstance", out created))
            {
                var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "MonggleNyang_Show");
                if (!created)
                {
                    // 이미 실행 중이면 그쪽의 돌보기 창을 열어 달라고 알려요
                    showEvent.Set();
                    return;
                }

                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                Game = GameState.Load();
                Sound.State = Game;
                Game.Tick(DateTime.UtcNow, offline: true);
                bool first = Game.FirstRun;
                if (first)
                {
                    Game.FirstRun = false;
                    Game.AutoStart = true;
                }
                AutoStart.Apply(Game.AutoStart);
                Game.Save();

                MainPet = new PetWindow(Game);
                MainPet.Show();
                CreateTray();

                clock = new System.Windows.Forms.Timer { Interval = 5000 };
                clock.Tick += (s, e) => OnClock();
                clock.Start();

                var hello = new System.Windows.Forms.Timer { Interval = 2500 };
                hello.Tick += (s, e) =>
                {
                    hello.Stop();
                    hello.Dispose();
                    if (first)
                    {
                        MainPet.Say("안녕! 나는 " + Game.PetName + "다옹!", false);
                        Sound.Play("meow");
                    }
                    Game.DailyBonus();
                    Native.TrimMemory();
                };
                hello.Start();

                ThreadPool.RegisterWaitForSingleObject(showEvent, (st, to) =>
                {
                    if (MainPet != null && !MainPet.IsDisposed) MainPet.BeginInvoke((Action)(() => { ShowPet(); OpenCare(0); }));
                }, null, -1, false);

                Application.ApplicationExit += (s, e) =>
                {
                    Game.Tick(DateTime.UtcNow);
                    Game.Save();
                    if (tray != null) { tray.Visible = false; tray.Dispose(); }
                };
                Application.Run(new ApplicationContext());
            }
        }

        /// <summary>
        /// 화면 미리보기 PNG를 만들어요 (GitHub Actions에서 화면이 잘 그려지는지 확인할 때 써요).
        /// 저장 파일은 건드리지 않아요.
        /// </summary>
        static void Shots(string dir)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            System.IO.Directory.CreateDirectory(dir);
            var g = new GameState { Coins = 135, Hunger = 62, Fun = 18, Clean = 90, Energy = 45, CareMinutes = 754, SoundOn = false };
            g.OwnedItems.Add("ribbon"); g.Look.Head = "ribbon"; g.OwnedBreeds.Add("tuxedo");
            g.Friends.Add(new FriendPet { Id = "a", Name = "보리", Owner = "someone", Message = "안녕!", Look = new Look { Breed = "calico", Head = "flower" } });
            Game = g;
            Sound.State = g;
            for (int t = 0; t < 5; t++)
            {
                using (var f = new CareForm(g, t))
                {
                    f.CreateControl();
                    using (var b = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                    {
                        f.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        b.Save(System.IO.Path.Combine(dir, "care-tab" + t + ".png"));
                    }
                }
            }
            using (var p = new PetWindow(g))
            {
                p.CreateControl();
                p.Say("잘 돌봐줘서 +1 코인!", true);
                using (var b = new Bitmap(p.Width, p.Height))
                {
                    p.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    b.Save(System.IO.Path.Combine(dir, "pet.png"));
                }
            }
        }

        static void OnClock()
        {
            clockTicks++;
            Game.Tick(DateTime.UtcNow);
            if (clockTicks % 12 == 0) Game.SaveIfDirty();       // 1분마다 저장
            if (clockTicks % 24 == 0 && care == null) Native.TrimMemory(); // 2분마다 메모리 정리
            if (clockTicks % 12 == 0) UpdateTrayText();
        }

        static void CreateTray()
        {
            tray = new NotifyIcon { Text = "몽글냥", Visible = true };
            try { tray.Icon = Pixel.MakeIcon(Game.Look); } catch { tray.Icon = SystemIcons.Application; }
            var m = new ContextMenuStrip();
            m.Items.Add("돌보기", null, (s, e) => OpenCare(0));
            m.Items.Add("옷장 / 상점", null, (s, e) => OpenCare(1));
            m.Items.Add("친구 펫 구경", null, (s, e) => OpenCare(3));
            var hide = new ToolStripMenuItem("숨기기");
            hide.Click += (s, e) => { if (PetHidden) ShowPet(); else HidePet(); };
            m.Items.Add(hide);
            m.Items.Add("펫 불러오기 (화면 가운데로)", null, (s, e) => { ShowPet(); ResetPet(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("끄기", null, (s, e) => Quit());
            m.Opening += (s, e) => hide.Text = PetHidden ? "다시 보이기" : "숨기기";
            tray.ContextMenuStrip = m;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) OpenCare(0); };
            UpdateTrayText();
        }

        static void UpdateTrayText()
        {
            if (tray == null) return;
            string t = "몽글냥 - " + Game.PetName + " (코인 " + Game.Coins + ")";
            tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        public static void OpenCare(int tab)
        {
            if (care == null || care.IsDisposed)
            {
                care = new CareForm(Game, tab);
                care.FormClosed += (s, e) => { care = null; Native.TrimMemory(); };
                care.Show();
            }
            else
            {
                care.ShowTab(tab);
                if (care.WindowState == FormWindowState.Minimized) care.WindowState = FormWindowState.Normal;
            }
            care.Activate();
        }

        public static void HidePet()
        {
            PetHidden = true;
            MainPet.Hide();
            tray.ShowBalloonTip(2000, "몽글냥", "트레이 아이콘을 오른쪽 클릭해서 다시 불러올 수 있어요.", ToolTipIcon.Info);
        }

        public static void ShowPet()
        {
            PetHidden = false;
            if (!MainPet.Visible) MainPet.Show();
        }

        static void ResetPet()
        {
            MainPet.Close();
            MainPet = new PetWindow(Game);
            MainPet.Show();
        }

        public static void RescalePets()
        {
            MainPet.ApplyScale();
            foreach (var v in visitors) if (!v.IsDisposed) v.ApplyScale();
        }

        public static void Visit(FriendPet p)
        {
            visitors.RemoveAll(v => v.IsDisposed);
            if (visitors.Count >= 3) { visitors[0].SendHome(); }
            var w = new PetWindow(Game, p);
            w.FormClosed += (s, e) => visitors.Remove(w);
            visitors.Add(w);
            w.Show();
        }

        public static void Quit()
        {
            Game.Save();
            Application.Exit();
        }
    }

    /// <summary>컴퓨터를 켜면 자동으로 실행 (현재 사용자 레지스트리의 Run 항목).</summary>
    internal static class AutoStart
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "MonggleNyang";

        public static void Apply(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key, true) ?? Registry.CurrentUser.CreateSubKey(Key))
                {
                    if (on) k.SetValue(Name, "\"" + Application.ExecutablePath + "\" --startup");
                    else if (k.GetValue(Name) != null) k.DeleteValue(Name, false);
                }
            }
            catch { }
        }
    }
}
