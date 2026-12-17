using System;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace BearReply
{
    internal static class LoginStart
    {
        const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run", Name="BearQuickReply";
        static string Command { get {return "\""+Forms.Application.ExecutablePath+"\"";} }
        public static bool Enabled
        {
            get
            {
                try
                {
                    using(var key=Registry.CurrentUser.OpenSubKey(Key))
                        return key!=null && String.Equals(key.GetValue(Name) as string,Command,StringComparison.OrdinalIgnoreCase);
                }
                catch(UnauthorizedAccessException) {return false;}
                catch(System.Security.SecurityException) {return false;}
            }
        }
        public static void Change(bool enable)
        {
            try
            {
                using(var key=Registry.CurrentUser.CreateSubKey(Key))
                {
                    if(enable) key.SetValue(Name,Command,RegistryValueKind.String);
                    else key.DeleteValue(Name,false);
                }
                if(Enabled!=enable) throw new InvalidOperationException("无法确认启动项状态。");
            }
            catch(Exception ex) {MessageBox.Show("开机自启设置失败。\n"+ex.Message,"小熊快回");}
        }
    }

    internal sealed partial class FloatWindow
    {
        readonly ChatWindow wechat=new ChatWindow();
        readonly DispatcherTimer watch=new DispatcherTimer(DispatcherPriority.Background);
        Rect chat=Rect.Empty;
        bool hiddenInTray,manualShow,desktopRunning;
        IntPtr manualFor;
        DateTime settleUntil;
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip menu;
        Drawing.Icon trayIcon;

        Forms.ToolStripMenuItem MenuItem(string title,Action action)
        {
            var item=new Forms.ToolStripMenuItem(title);
            item.Click+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                if(desktopRunning && !dialog && !busy) action();
            }));
            menu.Items.Add(item);
            return item;
        }

        public void StartDesktop()
        {
            trayIcon=Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            menu=new Forms.ContextMenuStrip();
            var show=MenuItem("展开小熊快回",Reveal);
            var hide=MenuItem("隐藏到托盘",HideToTray);
            MenuItem("窗口与微信设置…",()=>Modify("外观设置"));
            menu.Items.Add(new Forms.ToolStripSeparator());
            var follow=MenuItem("仅微信在前台时显示",()=>{
                db.FollowWeChat=!db.FollowWeChat;manualShow=false;hiddenInTray=false;
                SaveLayout();RefreshDesktop();
            });
            var snap=MenuItem("拖到微信边框自动吸附",()=>{
                db.SnapToWeChat=!db.SnapToWeChat;
                if(!db.SnapToWeChat) db.DockSide=SnapEdge.None;
                SaveLayout();
            });
            var detach=MenuItem("解除当前吸附",()=>{db.DockSide=SnapEdge.None;SaveLayout();Reveal();});
            var auto=MenuItem("开机自启",()=>LoginStart.Change(!LoginStart.Enabled));
            menu.Items.Add(new Forms.ToolStripSeparator());
            MenuItem("彻底退出",Close);
            menu.Opening+=(s,e)=>{
                if(dialog || busy) {e.Cancel=true;return;}
                show.Text=IsVisible && !folded?"显示主面板":"展开小熊快回";
                hide.Enabled=IsVisible;
                follow.Checked=db.FollowWeChat;snap.Checked=db.SnapToWeChat;
                detach.Enabled=db.DockSide!=SnapEdge.None;auto.Checked=LoginStart.Enabled;
            };
            tray=new Forms.NotifyIcon {Icon=trayIcon,Text="小熊快回 · 左键展开，右键设置",ContextMenuStrip=menu,Visible=true};
            tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left) Reveal();};
            tray.BalloonTipClicked+=(s,e)=>Reveal();
            Closed+=(s,e)=>{
                desktopRunning=false;watch.Stop();
                tray.Visible=false;tray.Dispose();menu.Dispose();trayIcon.Dispose();
            };
            desktopRunning=true;
            watch.Tick+=(s,e)=>RefreshDesktop();
            watch.Interval=TimeSpan.FromMilliseconds(120);
            RefreshDesktop();watch.Start();
            if(!IsVisible && !db.TrayTipShown)
            {
                db.TrayTipShown=true;SaveLayout();
                tray.ShowBalloonTip(4000,"小熊快回已就绪","打开微信时自动显示。左键小熊可展开，右键可设置或退出。",Forms.ToolTipIcon.Info);
            }
        }

        void HideToTray()
        {
            if(dialog || busy) return;
            if(tray==null){Close();return;}
            manualShow=false;hiddenInTray=true;Hide();
            tray.ShowBalloonTip(2000,"小熊快回已收至托盘","左键小熊重新展开，右键可彻底退出。",Forms.ToolTipIcon.Info);
        }

        void AlignDock(Library view)
        {
            if(view.DockSide==SnapEdge.None || !view.SnapToWeChat || chat.IsEmpty) return;
            var work=WorkArea(chat.Left+chat.Width/2,chat.Top+chat.Height/2);
            if(!folded)
            {
                Width=Clamp(view.Width,304,Math.Min(580,work.Width));
                Height=Clamp(view.Height,248,Math.Min(950,work.Height));
            }
            var point=Docking.Position(chat,work,view.DockSide,view.DockFraction,new Size(Width,Height),folded);
            if(Math.Abs(Left-point.X)>0.1) Left=point.X;
            if(Math.Abs(Top-point.Y)>0.1) Top=point.Y;
            view.X=Left;view.Y=Top;
        }

        internal bool WantsWindow(IntPtr foreground,bool chatActive)
        {
            if(chatActive) manualShow=false;
            if(manualShow)
            {
                if(manualFor==IntPtr.Zero || DateTime.UtcNow<settleUntil) manualFor=foreground;
                else if(manualFor!=foreground) manualShow=false;
            }
            return !hiddenInTray && (!db.FollowWeChat || chatActive || manualShow);
        }

        void RefreshDesktop()
        {
            if(!desktopRunning || dialog || busy || press!=null || Mouse.Captured!=null || menu.Visible) return;
            IntPtr current=ChatWindow.GetForegroundWindow();
            if(current==IntPtr.Zero && IsVisible) return;
            Rect active=wechat.Foreground(current,dpi);
            if(wechat.OwnWindow && IsVisible) return;
            SyncForeground(current,active);
        }
        void SyncForeground(IntPtr current,Rect active)
        {
            bool changed=active!=chat;
            chat=active;
            bool attached=!chat.IsEmpty && db.DockSide!=SnapEdge.None;
            var delay=TimeSpan.FromMilliseconds(attached && !hiddenInTray?32:120);
            if(watch.Interval!=delay) watch.Interval=delay;
            if(!WantsWindow(current,!chat.IsEmpty))
            {
                if(IsVisible) Hide();
                return;
            }
            if(changed && attached) AlignDock(db);
            if(!IsVisible) {Fit(db);Show();}
        }
    }
}
