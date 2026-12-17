using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Controls;

namespace BearReply
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            string folder=AppDomain.CurrentDomain.BaseDirectory;
            bool test=args.Length==1 && (args[0]=="--make-icon" || args[0]=="--test");
            try
            {
                if(test && args[0]=="--make-icon"){Look.MakeIcon(Path.Combine(folder,"bear.ico"));return 0;}
                var app=new Application();
                if(test && args[0]=="--test") {Checks.Run(folder);return 0;}
                bool first;
                using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\BearQuickReply_B53027",out first))
                {
                    if(!first){signal.Set();return 0;}
                    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BearQuickReply");
                    var window=new FloatWindow(new Store(root));
                    app.MainWindow=window;
                    app.ShutdownMode=ShutdownMode.OnMainWindowClose;
                    window.StartDesktop();
                    var listener=ThreadPool.RegisterWaitForSingleObject(signal,(state,timeout)=>
                        window.Dispatcher.BeginInvoke(new Action(window.Reveal)),null,-1,false);
                    try {return app.Run();}
                    finally {listener.Unregister(null);}
                }
            }
            catch(Exception ex)
            {
                if(test) File.WriteAllText(Path.Combine(folder,"diagnostic.txt"),ex.ToString());
                else MessageBox.Show("小熊快回运行遇到问题，已有数据仍保存在 %LOCALAPPDATA%\\BearQuickReply。\n"+ex.Message,"小熊快回");
                return 1;
            }
        }
    }

    static class Checks
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        static void CheckNative(FloatWindow window, byte[] dib)
        {
            IntPtr h=new WindowInteropHelper(window).EnsureHandle();
            Require((GetWindowLong(h,-20)&0x08000000)!=0,"WS_EX_NOACTIVATE");
            Require(SendMessage(h,0x21,h,new IntPtr(0x02010001)).ToInt32()==3,"MA_NOACTIVATE");
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write((ushort)0x4d42);writer.Write(14+dib.Length);writer.Write(0);writer.Write(54);
                writer.Write(dib);stream.Position=0;
                using(var bmp=new System.Drawing.Bitmap(stream))
                {
                    Require(bmp.Width==2 && bmp.Height==2 && bmp.GetPixel(0,0).R==255 && bmp.GetPixel(1,0).G==255 &&
                        bmp.GetPixel(0,1).B==255 && bmp.GetPixel(1,1).ToArgb()==-1,"Windows bitmap decode");
                }
            }
        }
        internal static void Require(bool valid,string label)
        {
            if(!valid) throw new Exception(label);
        }
        internal static void Snapshot(FloatWindow window,string file)
        {
            var visual=(FrameworkElement)window.Content;
            Size size=new Size(window.Width,window.Height);
            visual.Measure(size);visual.Arrange(new Rect(size));visual.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);
            using(var stream=File.Create(file)) Images.WritePng(bmp,stream);
        }
        public static void Run(string folder)
        {
            string output=Path.Combine(folder,"QuickReplyChecks");
            Directory.CreateDirectory(output);
            var store=new Store(Path.Combine(output,Guid.NewGuid().ToString("N")));
            Library lib=store.Read();
            Require(lib.Items.Count==3,"default replies");
            var window=new FloatWindow(store);
            Snapshot(window,Path.Combine(output,"home.png"));
            var scroll=(ScrollViewer)((DockPanel)((Border)((Grid)window.Content).Children[1]).Child).Children[3];
            var cards=(StackPanel)scroll.Content;
            var first=(Border)cards.Children[0];
            Require(cards.ActualHeight<=scroll.ViewportHeight+1,"default card overflow");
            window.MarkCopied(first,(StackPanel)((Grid)((StackPanel)first.Child).Children[0]).Children[1]);
            Snapshot(window,Path.Combine(output,"copied.png"));
            window.ChangeTab(true);Snapshot(window,Path.Combine(output,"empty.png"));
            window.Toggle();Snapshot(window,Path.Combine(output,"fold.png"));window.Toggle();
            var raw=BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,
                new byte[]{0,0,255,255,0,255,0,255,255,0,0,255,0,0,0,0},8);
            var bytes=Images.Dib(raw);
            Require(bytes.Length==56 && bytes[40]==255 && bytes[43]==255 && bytes[44]==255 && bytes[45]==255 && bytes[50]==255,"DIB alpha, colors, stride");
            Require(Encoding.Unicode.GetString(Pasteboard.Unicode("甲\n乙\r\n丙"))=="甲\r\n乙\r\n丙\0","Unicode");
            Entry entry=store.Import(Images.Load(Path.Combine(output,"home.png"),0),"客服截图");
            lib.Items.Add(entry);
            store.Save(lib);lib.Items[0].Text="测试\n第二行 😀";lib.Font=18;store.Save(lib);
            var loaded=store.Read();
            Require(loaded.Items.Count==4 && loaded.Items[3].IsImage && loaded.Items[0].Text==lib.Items[0].Text && loaded.Font==18,"persistence");
            Require(Images.Load(store.ImagePath(entry.Image),200).PixelHeight==200,"image import");
            window.Render(loaded);
            Snapshot(window,Path.Combine(output,"pictures.png"));
            CheckNative(window,bytes);
            foreach(string name in new[]{"编辑话术","管理图片","添加图片","外观设置"})
            {
                var dialog=new PanelDialog(window,name);
                if(name=="外观设置") dialog.Settings(loaded,()=>{});
                else if(name=="添加图片") dialog.AddImages(loaded,store);
                else dialog.Edit(loaded,name=="编辑话术"?loaded.Items[0]:loaded.Items[3],store);
                var page=(FrameworkElement)dialog.Content;
                page.Measure(new Size(398,Double.PositiveInfinity));
                var size=new Size(398,Math.Ceiling(page.DesiredSize.Height));
                page.Arrange(new Rect(size));page.UpdateLayout();
                var bmp=new RenderTargetBitmap(398,(int)size.Height,96,96,PixelFormats.Pbgra32);bmp.Render(page);
                using(var stream=File.Create(Path.Combine(output,name+".png"))) Images.WritePng(bmp,stream);
            }
            FloatWindow.CheckSorting(output);
            FloatWindow.CheckDesktop(output);
            File.WriteAllText(Path.Combine(output,"result.txt"),"OK "+DateTime.Now.ToString("s")+" / defaults, layout, Unicode, PNG, bitmap, persistence, focus, dialogs, sorting, cancellation, scrolling, WeChat visibility, docking, screens");
        }
    }
}
