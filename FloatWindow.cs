using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using Forms=System.Windows.Forms;

namespace BearReply
{
    internal sealed partial class FloatWindow : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        const int ExStyle=-20, NoActivate=0x08000000, MouseActivate=0x21;
        readonly Store store;
        Library db;
        IntPtr hwnd;
        bool pictures, folded, busy, dialog;
        double textOffset, imageOffset;
        readonly Dictionary<string,ImageSource> cache=new Dictionary<string,ImageSource>();
        readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(1550) };
        readonly DispatcherTimer saveDelay=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(450) };
        Action restoreCard;
        ScrollViewer scroller;
        TextBlock status;
        StackPanel tip;
        Border frame;
        public FloatWindow(Store files)
        {
            store=files; db=store.Read();
            folded=db.IsFolded;
            Title="小熊快回"; FontFamily=Look.Face;
            Topmost=true; ShowInTaskbar=false; ShowActivated=false;
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true; Background=Brushes.Transparent;
            WindowStartupLocation=WindowStartupLocation.Manual;
            UseLayoutRounding=true; SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            SourceInitialized+=(s,e)=>{
                hwnd=new WindowInteropHelper(this).Handle;
                SetWindowLong(hwnd,ExStyle,GetWindowLong(hwnd,ExStyle)|NoActivate|0x80);
                HwndSource.FromHwnd(hwnd).AddHook(Hook);
            };
            timer.Tick+=(s,e)=>ResetFeedback();
            saveDelay.Tick+=(s,e)=>{if(press!=null) return;saveDelay.Stop();SaveLayout();};
            Closing+=(s,e)=>{ if(dialog || busy){e.Cancel=true;return;} CancelSort(); saveDelay.Stop(); SaveLayout(); };
            PreviewMouseRightButtonDown+=(s,e)=>{
                ignoreRightClick=press!=null;
                if(ignoreRightClick) { CancelSort();e.Handled=true; }
            };
            Rect area=WorkArea(db.X,db.Y);
            if(Double.IsNaN(db.X)||Double.IsNaN(db.Y))
            {
                db.X=area.Right-db.Width-12;
                db.Y=area.Top+Math.Max(8,(area.Height-db.Height)/2);
            }
            Render(db);
        }

        static IntPtr Hook(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
        {
            if(msg==MouseActivate) { handled=true;return new IntPtr(3); } // MA_NOACTIVATE
            return IntPtr.Zero;
        }

        static readonly double dpi=ReadScale();
        static double ReadScale()
        {
            using(var g=System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX/96.0;
        }
        public static Rect WorkArea(double x,double y)
        {
            var screen=Double.IsNaN(x)||Double.IsNaN(y) ? Forms.Screen.PrimaryScreen :
                Forms.Screen.FromPoint(new System.Drawing.Point((int)((x+25)*dpi),(int)((y+25)*dpi)));
            var a=screen.WorkingArea;
            return new Rect(a.Left/dpi,a.Top/dpi,a.Width/dpi,a.Height/dpi);
        }
        static double Clamp(double value,double min,double max) {return Math.Min(max,Math.Max(min,value));}
        void Fit(Library view)
        {
            Rect a=WorkArea(view.X,view.Y);
            Width=folded?64:Clamp(view.Width,304,Math.Min(580,a.Width));
            Height=folded?64:Clamp(view.Height,248,Math.Min(950,a.Height));
            Left=Clamp(view.X,a.Left,a.Right-Width);
            Top=Clamp(view.Y,a.Top,a.Bottom-Height);
            view.X=Left;view.Y=Top;
            AlignDock(view);
        }
        void SaveLayout()
        {
            try
            {
                store.Save(db);
            }
            catch(Exception){if(!folded && status!=null) Feedback("保存失败，请检查磁盘空间",true);}
        }

        void Drag(FrameworkElement target,bool resize,bool toggle)
        {
            Point start=new Point();
            double x=0,y=0,w=0,h=0;
            bool moved=false,tracking=false;
            SnapEdge candidate=SnapEdge.None;
            double anchor=0;
            EventHandler poll=null;
            target.Cursor=resize?Cursors.SizeNWSE:toggle?Cursors.Hand:Cursors.SizeAll;
            Action<Point> move=point=>{
                Vector delta=(point-start)/dpi;
                if(!moved && delta.Length<3) return;
                moved=true;
                if(resize)
                {
                    Rect area=WorkArea(x,y);
                    db.Width=Clamp(w+delta.X,304,Math.Min(580,area.Right-x));
                    db.Height=Clamp(h+delta.Y,248,Math.Min(950,area.Bottom-y));
                    Width=db.Width;Height=db.Height;
                }
                else
                {
                    Left=x+delta.X;Top=y+delta.Y;
                    var cursor=new Point(point.X/dpi,point.Y/dpi);
                    SnapEdge side=db.SnapToWeChat?Docking.Pick(chat,new Rect(Left,Top,Width,Height),cursor):SnapEdge.None;
                    if(side!=SnapEdge.None) anchor=Docking.Fraction(chat,side,cursor);
                    if(side!=candidate)
                    {
                        candidate=side;
                        HighlightEdge(side);
                    }
                }
            };
            Action<bool> finish=commit=>{
                if(!tracking) return;
                tracking=false;
                CompositionTarget.Rendering-=poll;
                if(target.IsMouseCaptured) target.ReleaseMouseCapture();
                if(candidate!=SnapEdge.None) HighlightEdge(SnapEdge.None);
                if(!commit)
                {
                    if(resize){db.Width=w;db.Height=h;}
                    Fit(db);return;
                }
                if(moved)
                {
                    db.X=Left;db.Y=Top;
                    if(!resize)
                    {
                        db.DockSide=candidate;
                        if(candidate!=SnapEdge.None)
                        {
                            db.DockFraction=anchor;
                            if(!folded) {Toggle();return;}
                        }
                    }
                    Fit(db);
                    saveDelay.Stop();saveDelay.Start();
                }
                else if(toggle) Toggle();
            };
            poll=(s,e)=>{
                if(!tracking) return;
                var point=Forms.Control.MousePosition;
                move(new Point(point.X,point.Y));
                if(GetAsyncKeyState(Forms.SystemInformation.MouseButtonsSwapped?2:1)>=0) finish(true);
            };
            target.MouseLeftButtonDown+=(s,e)=>{
                if(e.Handled || busy || dialog || tracking) return;
                start=PointToScreen(e.GetPosition(this)); x=Left;y=Top;w=Width;h=Height;
                moved=false;candidate=SnapEdge.None;
                tracking=target.CaptureMouse();
                if(tracking) CompositionTarget.Rendering+=poll;
                e.Handled=true;
            };
            target.MouseLeftButtonUp+=(s,e)=>{
                if(!tracking) return;
                move(PointToScreen(e.GetPosition(this)));
                finish(true);e.Handled=true;
            };
            target.LostMouseCapture+=(s,e)=>finish(false);
        }

        void HighlightEdge(SnapEdge edge)
        {
            bool active=edge!=SnapEdge.None;
            if(folded) {frame.Background=Look.B(active?"#52D5AA":Look.White);return;}
            frame.BorderBrush=Look.B(active?Look.Accent:"#C6DAD3");
            ResetFeedback();
            if(!active) return;
            string side=edge==SnapEdge.Left?"左":edge==SnapEdge.Right?"右":edge==SnapEdge.Top?"上":"下";
            Feedback("松手吸附到微信"+side+"边，收成小熊",false);timer.Stop();
        }

        internal void Toggle()
        {
            if(busy) return;
            if(!folded) {RememberScroll();db.X=Left+Width-64;}
            else db.X=Left+64-db.Width;
            folded=!folded;db.IsFolded=folded;Render(db);SaveLayout();
        }
        public void Reveal()
        {
            if(dialog || busy) return;
            hiddenInTray=false;
            manualShow=true;
            manualFor=IntPtr.Zero;
            settleUntil=DateTime.UtcNow.AddMilliseconds(400);
            if(folded) Toggle();
            Fit(db); Topmost=false; Topmost=true;
            if(!IsVisible) Show();
        }

        void RememberScroll()
        {
            if(scroller==null) return;
            if(pictures) imageOffset=scroller.VerticalOffset;
            else textOffset=scroller.VerticalOffset;
        }
        internal void ChangeTab(bool image)
        {
            if(busy) return;
            RememberScroll(); pictures=image;Render(db);
        }

        void Modify(string kind,Entry original=null)
        {
            if(busy || dialog) return;
            dialog=true; RememberScroll();
            var copy=db.Copy();
            bool accepted=false;
            try
            {
                var editor=new PanelDialog(this,kind);
                if(kind=="外观设置") editor.Settings(copy,()=>Render(copy));
                else if(kind=="添加图片") editor.AddImages(copy,store);
                else editor.Edit(copy,original,store);
                accepted=editor.Open();
                if(accepted)
                {
                    if(!copy.SnapToWeChat) copy.DockSide=SnapEdge.None;
                    store.Save(copy);
                    if(copy.FollowWeChat!=db.FollowWeChat) manualShow=false;
                    db=copy;
                    if(editor.StartupChange.HasValue) LoginStart.Change(editor.StartupChange.Value);
                    if(original!=null && original.IsImage && !db.Items.Any(i=>i.Image==original.Image))
                    {
                        cache.Remove(original.Image);
                        File.Delete(store.ImagePath(original.Image));
                    }
                    if(kind=="添加图片") imageOffset=Double.PositiveInfinity;
                    if(kind=="添加话术") textOffset=Double.PositiveInfinity;
                }
            }
            catch(Exception ex){ MessageBox.Show("操作未完整执行，请检查文件。\n"+ex.Message,"小熊快回"); }
            finally {dialog=false;Render(db);RefreshDesktop();}
        }

        void AddEntry(){ Modify(pictures?"添加图片":"添加话术"); }
        void ResetFeedback()
        {
            timer.Stop();
            if(restoreCard!=null){restoreCard();restoreCard=null;}
            if(tip!=null) tip.Visibility=Visibility.Visible;
            if(status!=null) status.Visibility=Visibility.Collapsed;
        }
        void Feedback(string message,bool error)
        {
            if(folded) return;
            tip.Visibility=Visibility.Collapsed;status.Visibility=Visibility.Visible;
            status.Text=message;status.Foreground=Look.B(error?Look.Red:Look.Green);
            timer.Stop();timer.Start();
        }

        internal void MarkCopied(Border card,FrameworkElement check)
        {
            card.Tag="copied";card.Background=Look.B("#D9F6EB");card.BorderBrush=Look.B("#4AB596");
            check.Visibility=Visibility.Visible;
            restoreCard=()=>{
                card.Tag=null;
                card.Background=Look.B(card.IsMouseOver?"#F3FCF8":Look.White);
                card.BorderBrush=Look.B(card.IsMouseOver?"#94CCBA":Look.Line);
                check.Visibility=Visibility.Collapsed;
            };
            Feedback((pictures?"图片":"话术")+"已复制，按 Ctrl + V 粘贴",false);
        }
        async void Copy(Entry item,Border card,FrameworkElement check)
        {
            if(busy || dialog) return;
            ResetFeedback();
            busy=true;
            try
            {
                if(item.IsImage)
                {
                    string file=store.ImagePath(item.Image);
                    Feedback("正在复制图片…",false);
                    timer.Stop();
                    IntPtr owner=hwnd;
                    await Task.Run(()=>{
                        byte[] png=File.ReadAllBytes(file);
                        Pasteboard.Put(owner,Images.Dib(Images.Load(file,0)),png);
                    });
                }
                else Pasteboard.Put(hwnd,Pasteboard.Unicode(item.Text),null);
                MarkCopied(card,check);
            }
            catch(Exception ex)
            {
                Feedback(ex is IOException && ex.Message.StartsWith("剪贴板") ? ex.Message :
                    item.IsImage?"复制失败，请检查图片或重试":"复制失败，请再点一次",true);
            }
            finally {busy=false;}
        }

        Border Card(Entry item,Library view,bool sortable)
        {
            var card=Look.Box(Look.White,14);
            card.BorderBrush=Look.B(Look.Line);card.BorderThickness=new Thickness(1);
            card.Margin=new Thickness(0,0,0,8);
            card.Padding=new Thickness(13,8,10,12);
            card.Cursor=Cursors.Hand;
            var panel=new StackPanel();card.Child=panel;
            var line=Look.Columns(0,-1,0,0,0);
            var edit=Look.Btn(Look.Icon("dots",18),"编辑、排序或删除",()=>Modify(item.IsImage?"管理图片":"编辑话术",item),
                "Transparent","#E1EFEA",29,27);
            var check=Look.Row(Look.Icon("check",17,Look.Green),Look.Label(" 已复制",13,Look.Green,true));
            check.Visibility=Visibility.Collapsed;
            Look.Add(line,edit,4);Look.Add(line,check,2);
            var handle=Look.Box("Transparent",6,Look.Icon("sort",17,"#829A92"));
            handle.Width=26;handle.Height=27;handle.Cursor=Cursors.SizeNS;
            handle.ToolTip="按住上下拖动排序";handle.Visibility=sortable?Visibility.Visible:Visibility.Collapsed;
            handle.MouseEnter+=(s,e)=>handle.Background=Look.B("#DBEEE7");
            handle.MouseLeave+=(s,e)=>handle.Background=Brushes.Transparent;
            Look.Add(line,handle,3);
            var title=Look.Label(item.Title,14,Look.Ink,true);
            Look.Add(line,title,1);
            if(!item.IsImage)
            {
                string color=item.Icon=="bag"?"#A3631C":item.Icon=="globe"?"#496CC4":Look.Green;
                var icon=Look.Icon(item.Icon,17,color);
                icon.Margin=new Thickness(0,0,7,0);Look.Add(line,icon,0);
                panel.Children.Add(line);
                var body=Look.Label(item.Text,view.Font);
                body.TextWrapping=TextWrapping.Wrap;body.TextTrimming=TextTrimming.None;
                body.LineHeight=Math.Round(view.Font*1.48);
                body.Margin=new Thickness(0,3,2,0);
                panel.Children.Add(body);
            }
            else
            {
                var layout=Look.Columns(90,-1);
                layout.Margin=new Thickness(0,3,0,0);panel.Children.Add(layout);
                var preview=Look.Box("#F0F4F2",8);preview.Height=70;preview.Margin=new Thickness(0,0,10,0);
                Look.Add(layout,preview,0);
                try
                {
                    ImageSource src;
                    if(!cache.TryGetValue(item.Image,out src))
                    {
                        src=Images.Load(store.ImagePath(item.Image),200);cache[item.Image]=src;
                    }
                    preview.Child=new Image { Source=src,Stretch=Stretch.Uniform };
                }
                catch {preview.Child=Look.Label("图片失效",13,Look.Red);}
                var info=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                info.Children.Add(line); Look.Add(layout,info,1);
                var action=Look.Box(Look.Tint,8,Look.Row(Look.Icon("copy",15,Look.Green),Look.Label("  复制图片",13,Look.Green,true)));
                action.Padding=new Thickness(10,7,10,7);action.HorizontalAlignment=HorizontalAlignment.Left;
                action.Margin=new Thickness(0,6,0,0);info.Children.Add(action);
            }
            card.MouseEnter+=(s,e)=>{if(card.Tag==null){card.Background=Look.B("#F3FCF8");card.BorderBrush=Look.B("#94CCBA");}};
            card.MouseLeave+=(s,e)=>{if(card.Tag==null){card.Background=Look.B(Look.White);card.BorderBrush=Look.B(Look.Line);}};
            BindSort(card,item,edit,handle,()=>Copy(item,card,check));
            card.MouseRightButtonUp+=(s,e)=>{if(!ignoreRightClick)Modify(item.IsImage?"管理图片":"编辑话术",item);};
            return card;
        }

        Button Tab(bool image,int count)
        {
            bool selected=image==pictures;
            string color=selected?Look.Green:Look.Muted;
            var amount=Look.Label(count.ToString(),12,color,true);
            var badge=Look.Box(selected?Look.Tint:"#DDE7E4",8,amount);
            badge.Padding=new Thickness(6,0,6,1);badge.Height=19;badge.Margin=new Thickness(6,0,0,0);
            badge.VerticalAlignment=VerticalAlignment.Center;
            var content=Look.Row(Look.Icon(image?"image":"reply",16,color), Look.Label(image?"  图片":"  话术",14,color,true),badge);
            return Look.Btn(content,null,()=>ChangeTab(image),selected?Look.White:"Transparent",selected?Look.White:"#D8EAE4",Double.NaN,33);
        }

        internal void Render(Library view)
        {
            CancelSort();ResetFeedback();Fit(view);
            Opacity=folded?0.98:Clamp(view.Opacity,0.6,1);
            if(folded)
            {
                var small=Look.Box(Look.White,17,Look.Logo(48));
                frame=small;
                small.Margin=new Thickness(5); small.ToolTip=view.SnapToWeChat?"点击展开，拖到微信边框可吸附":"点击展开，拖动可移动";
                Drag(small,false,true);Content=small;return;
            }
            var shell=Look.Box(Look.Paper,21);
            frame=shell;
            shell.Margin=new Thickness(7);shell.BorderBrush=Look.B("#C6DAD3");shell.BorderThickness=new Thickness(1);
            shell.Background=new LinearGradientBrush(Look.B("#E9F5F0").Color,Look.B("#F4F7F6").Color,90) { EndPoint=new Point(0,0.54) };
            var shadow=Look.Box(Look.White,21);shadow.Margin=shell.Margin;
            shadow.Effect=new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=12,ShadowDepth=2,Opacity=0.20,Color=Look.B("#162F27").Color };
            var main=new DockPanel {Margin=new Thickness(12,11,12,0)};shell.Child=main;
            var header=Look.Columns(-1,32,6,58);header.Height=36;
            var brand=Look.Row(Look.Logo(33), Look.Label("  小熊快回",17,Look.Ink,true));
            brand.Background=Brushes.Transparent; Drag(brand,false,false);
            Look.Add(header,brand,0);
            Look.Add(header,Look.Tool("gear","窗口与微信设置",()=>Modify("外观设置")),1);
            Look.Add(header,Look.Btn(Look.Icon("fold",22,Look.Green),"收起成小熊，点小熊展开",Toggle,
                "#D6EDE5","#BFE6D8",58,36),3);
            DockPanel.SetDock(header,Dock.Top); main.Children.Add(header);
            var bar=Look.Columns(-1,9,40);
            bar.Margin=new Thickness(0,11,0,11);
            var tabs=Look.Columns(-1,-1);var rail=Look.Box("#DFEBE7",12,tabs);
            rail.Padding=new Thickness(3);
            int imageCount=view.Items.Count(i=>i.IsImage);
            Look.Add(tabs,Tab(false,view.Items.Count-imageCount),0);Look.Add(tabs,Tab(true,imageCount),1);
            Look.Add(bar,rail,0);
            Look.Add(bar,Look.Btn(Look.Icon("plus",23,Look.White),pictures?"添加图片":"添加话术",AddEntry,Look.Accent,"#086552",40,39),2);
            DockPanel.SetDock(bar,Dock.Top);main.Children.Add(bar);
            var footer=Look.Columns(-1,24);footer.Height=35;
            tip=Look.Row(Look.Label("点击复制 · 拖动排序 · ",12,Look.Muted),
                Look.Label("Ctrl + V",12,Look.Muted,true),Look.Label(" 粘贴",12,Look.Muted));
            tip.Margin=new Thickness(4,0,0,4);
            status=Look.Label("",13,Look.Green,true);status.Visibility=Visibility.Collapsed;
            status.Margin=tip.Margin;
            Look.Add(footer,tip,0);Look.Add(footer,status,0);
            var grip=Look.Box("Transparent",0,Look.Icon("grip",20,"#829A92"));
            grip.ToolTip="拖动调整大小";Drag(grip,true,false);Look.Add(footer,grip,1);
            DockPanel.SetDock(footer,Dock.Bottom);main.Children.Add(footer);
            var stack=new SortPanel();
            var visible=view.Items.Where(i=>i.IsImage==pictures).ToList();
            foreach(Entry item in visible)stack.Children.Add(Card(item,view,visible.Count>1));
            if(visible.Count==0)
            {
                var empty=new StackPanel {VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
                empty.Children.Add(Look.Icon(pictures?"image":"reply",38,Look.Green));
                var hint=Look.Label(pictures?"把常发的图片放在这里":"把常用的回复放在这里",15,Look.Muted);
                hint.Margin=new Thickness(0,14,0,14);empty.Children.Add(hint);
                empty.Children.Add(Look.ActionButton(pictures?"添加图片":"添加话术",AddEntry,true,112));main.Children.Add(empty);
                scroller=null;
            }
            else
            {
                ((Border)stack.Children[stack.Children.Count-1]).Margin=new Thickness(0);
                scroller=new ScrollViewer { Content=stack, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false };
                scroller.ScrollChanged+=(s,e)=>{if(press!=null && press.Active) TrackSort(press.Last);};
                main.Children.Add(scroller);
                double offset=pictures?imageOffset:textOffset;
                if(Double.IsPositiveInfinity(offset)) scroller.ScrollToEnd();
                else scroller.ScrollToVerticalOffset(offset);
            }
            var root=new Grid();root.Children.Add(shadow);root.Children.Add(shell);Content=root;
        }
    }
}
