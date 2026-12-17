using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Linq;

namespace BearReply
{
    internal sealed partial class FloatWindow
    {
        internal static void CheckDesktop(string output)
        {
            var store=new Store(Path.Combine(output,Guid.NewGuid().ToString("N")));
            // Verify old libraries receive the defaults without replacing the user's entries.
            File.WriteAllText(Path.Combine(store.Root,"library.xml"),
                "<Library><Items><Entry><Title>自定义</Title><Text>你好</Text></Entry></Items></Library>");
            var w=new FloatWindow(store);
            Checks.Require(w.db.FollowWeChat && w.db.SnapToWeChat && w.db.Items[0].Text=="你好","upgrade defaults");
            var first=new IntPtr(123);var second=new IntPtr(456);
            Checks.Require(ChatWindow.Matches("Weixin") && ChatWindow.Matches("WeChat") && !ChatWindow.Matches("WeChatAppEx"),"WeChat names");
            Checks.Require(!w.WantsWindow(first,false) && w.WantsWindow(second,true) && !w.WantsWindow(first,false),"follow chat");
            w.manualShow=true;
            Checks.Require(w.WantsWindow(first,false) && !w.WantsWindow(second,false),"manual reveal expires");
            w.hiddenInTray=true;Checks.Require(!w.WantsWindow(second,true),"tray stays hidden");
            w.hiddenInTray=false;w.db.FollowWeChat=false;
            Checks.Require(w.WantsWindow(first,false),"always on top");
            var chat=new Rect(320,200,800,540);
            var work=new Rect(0,0,1600,900);
            var box=new Rect(540,340,64,64);
            Checks.Require(Docking.Pick(chat,box,new Point(565,360))==SnapEdge.None,"no snap in middle");
            Checks.Require(Docking.Pick(Rect.Empty,box,new Point(565,360))==SnapEdge.None,"no chat");
            Checks.Require(Docking.Pick(chat,new Rect(1110,300,362,482),new Point(1240,332))==SnapEdge.Right,"panel edge");
            foreach(var side in new[]{SnapEdge.Left,SnapEdge.Right,SnapEdge.Top,SnapEdge.Bottom})
            {
                var cursor=new Point(side==SnapEdge.Left?320:side==SnapEdge.Right?1120:720,
                    side==SnapEdge.Top?200:side==SnapEdge.Bottom?740:470);
                Checks.Require(Docking.Pick(chat,box,cursor)==side && Docking.Fraction(chat,side,cursor)==0.5,"pick "+side);
                foreach(var screen in new[]{work,new Rect(-1920,-120,1920,1080)})
                foreach(var ratio in new[]{0.0,0.35,1.0})
                foreach(var size in new[]{new Size(64,64),new Size(362,482)})
                {
                    var point=Docking.Position(screen,screen,side,ratio,size,size.Width==64);
                    Checks.Require(screen.Contains(new Rect(point,size)),"maximized on "+side);
                }
            }
            w.chat=chat;w.db.DockSide=SnapEdge.Right;w.db.DockFraction=0.5;
            var main=(DockPanel)((Border)((Grid)w.Content).Children[1]).Child;
            var buttons=((Grid)main.Children[0]).Children.OfType<Button>().ToList();
            Checks.Require(buttons.Count==2 && buttons.Last().Width>=56,"only settings and wide collapse button");
            buttons.Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var data=store.Read();
            Checks.Require(data.IsFolded && data.DockSide==SnapEdge.Right && data.DockFraction==0.5 && w.Width==64,"persist icon");
            var reopened=new FloatWindow(store);
            Checks.Require(reopened.folded && reopened.Width==64,"restore icon");
            reopened.chat=chat;reopened.Toggle();
            Checks.Require(!reopened.folded && reopened.Width==362 && reopened.db.DockSide==SnapEdge.Right,"expand while attached");
            var old=Docking.Position(chat,work,SnapEdge.Right,0.5,new Size(64,64),true);
            var moved=Docking.Position(new Rect(390,200,840,600),work,SnapEdge.Right,0.5,new Size(64,64),true);
            Checks.Require(moved.X-old.X==110 && moved.Y-old.Y==30,"follow move and resize");
        }
    }
}
