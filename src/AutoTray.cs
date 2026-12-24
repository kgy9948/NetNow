// Windows 와 함께 켜졌을 때만 쓰는 알림 영역 아이콘 (직접 연 NetNow 는 예전처럼 창을 닫으면 끝남)
using System;
using System.Linq;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace NetNow
{
    public sealed partial class MainForm
    {
        /// <summary>저절로 켜진 방식 (첫 창에서 한 번 씀)</summary>
        internal static AutoLaunch Started;
        static NotifyIcon _tray; static bool _exit;

        void SetupAuto()
        {
            Kit.ShowRequested -= OnShowRequested; Kit.ShowRequested += OnShowRequested;
            var a = Started; Started = null;
            if (a != null && _tray == null)
            {
                _tray = new NotifyIcon { Icon = Icon, Text = "FireGuard", Visible = true }; NoFlicker.KeepTrayIcon(_tray);
                var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
                m.Items.Add(I18n.T("FireGuard 열기"), null, (s, e) => ShowMain()); m.Items.Add(new ToolStripSeparator());
                m.Items.Add(I18n.T("FireGuard 끝내기"), null, (s, e) => { _exit = true; Current()?.Close(); });
                _tray.ContextMenuStrip = m; _tray.DoubleClick += (s, e) => ShowMain();
            }
            Shown += (s, e) =>
            {
                AutoStart.Check(this); if (a == null) return;
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return; if (!a.Window && !Kit.ShowAsked) Hide();
                    if (a.Notify) _tray.ShowBalloonTip(4000, "FireGuard", I18n.F("{0} 을(를) 관리자 권한으로 켰습니다.", "FireGuard"), ToolTipIcon.Info);
                    a = null;
                }));
            };
        }
        static MainForm Current() => Application.OpenForms.OfType<MainForm>().LastOrDefault();
        static void OnShowRequested() { try { Current()?.BeginInvoke(new Action(ShowMain)); } catch { } }
        static void ShowMain() { var f = Current(); if (f == null) return; f.Show(); if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal; f.Activate(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_tray != null && !_exit && !Rebuilding && e.CloseReason == CloseReason.UserClosing && !Kit.Relaunching)
            {
                e.Cancel = true; Hide();
                if (!Kit.GetBool("tray.told", false)) { Kit.Set("tray.told", true); _tray.ShowBalloonTip(4000, "FireGuard", I18n.T("FireGuard 가 알림 영역에 있습니다. 끝내려면 아이콘을 오른쪽 클릭하세요."), ToolTipIcon.Info); }
            }
            base.OnFormClosing(e);
            if (!e.Cancel && !Rebuilding && _tray != null) _tray.Visible = false;
        }
    }
}
