using System;
using System.Windows.Forms;

namespace MonggleNyang
{
    /// <summary>
    /// Windows 알림을 눈치채는 곳. 서버나 특별한 권한 없이 두 가지 신호를 봐요.
    /// 1) 작업 표시줄 아이콘이 깜빡일 때 (카톡, 디스코드, 팀즈 메시지 등) - 셸 훅
    /// 2) Windows 알림 토스트 창이 화면에 나타날 때 - WinEvent 훅
    /// </summary>
    internal static class Notifications
    {
        static PetWindow pet;
        static int shellMsg;
        static IntPtr hook = IntPtr.Zero;
        static Native.WinEventProc proc; // GC가 치우지 않게 붙잡아 둬요
        static DateTime last = DateTime.MinValue;

        public static void Attach(PetWindow w)
        {
            pet = w;
            try
            {
                shellMsg = Native.RegisterWindowMessage("SHELLHOOK");
                Native.RegisterShellHookWindow(w.Handle);
            }
            catch { }
            if (hook == IntPtr.Zero)
            {
                try
                {
                    proc = OnWinEvent;
                    hook = Native.SetWinEventHook(Native.EVENT_OBJECT_SHOW, Native.EVENT_OBJECT_SHOW, IntPtr.Zero, proc, 0, 0,
                        Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
                }
                catch { }
            }
        }

        public static void Detach(PetWindow w)
        {
            try { Native.DeregisterShellHookWindow(w.Handle); } catch { }
            if (pet == w) pet = null;
            if (hook != IntPtr.Zero) { Native.UnhookWinEvent(hook); hook = IntPtr.Zero; }
        }

        public static bool IsShellFlash(ref Message m)
        {
            if (shellMsg == 0 || m.Msg != shellMsg) return false;
            int code = m.WParam.ToInt32();
            return code == Native.HSHELL_FLASH && Debounce();
        }

        static void OnWinEvent(IntPtr h, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;
            try
            {
                string cls = Native.ClassOf(hwnd);
                if (cls != "Windows.UI.Core.CoreWindow" && cls != "XamlExplorerHostIslandWindow") return;
                string title = Native.TitleOf(hwnd);
                if (title.IndexOf("알림", StringComparison.Ordinal) < 0 &&
                    title.IndexOf("notification", StringComparison.OrdinalIgnoreCase) < 0) return;
                if (!Debounce()) return;
                var p = pet;
                if (p != null && !p.IsDisposed) p.BeginInvoke((Action)p.Perk);
            }
            catch { }
        }

        static bool Debounce()
        {
            var now = DateTime.UtcNow;
            if ((now - last).TotalSeconds < 3) return false;
            last = now;
            return true;
        }
    }
}
