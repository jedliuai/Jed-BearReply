using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BearReply
{
    internal sealed partial class FloatWindow
    {
        // Drive the same layout and gesture code as the mouse handlers, without touching the clipboard.
        internal static void CheckSorting(string output)
        {
            var files=new Store(Path.Combine(output,Guid.NewGuid().ToString("N")));
            var lib=Library.Defaults();
            string first=lib.Items[0].Title,second=lib.Items[1].Title;
            var sample=Images.Load(Path.Combine(output,"home.png"),0);
            lib.Items.Insert(1,files.Import(sample,"第一张"));
            lib.Items.Insert(3,files.Import(sample,"第二张"));
            lib.Items.Add(files.Import(sample,"第三张"));
            files.Save(lib);
            var w=new FloatWindow(files);
            Action layout=()=>{
                var root=(FrameworkElement)w.Content;
                root.Measure(new Size(w.Width,w.Height));
                root.Arrange(new Rect(0,0,w.Width,w.Height));root.UpdateLayout();
            };
            Func<int,bool,Point> start=(n,handle)=>{
                layout();
                var list=(SortPanel)w.scroller.Content;
                var card=(Border)list.Children[n];
                var item=w.db.Items.Where(i=>i.IsImage==w.pictures).ElementAt(n);
                var pt=new Point(150,VisualTreeHelper.GetOffset(card).Y-w.scroller.VerticalOffset+28);
                w.Arm(card,item,handle,pt);
                return pt;
            };
            var p=start(0,false);
            Checks.Require(w.ReleaseSort(p+new Vector(3,4)),"micro movement should copy");
            p=start(0,true);
            Checks.Require(!w.ReleaseSort(p),"click handle should never copy");
            p=start(0,false);
            w.TrackSort(p+new Vector(0,10));
            Checks.Require(!w.ReleaseSort(p),"drag back must not copy");
            p=start(0,true);
            w.TrackSort(p+new Vector(0,74));
            Checks.Require(w.press.Slots.Index==1,"advance");
            w.TrackSort(p+new Vector(0,53));
            Checks.Require(w.press.Slots.Index==1,"midpoint stability");
            w.TrackSort(p+new Vector(0,36));
            Checks.Require(w.press.Slots.Index==0,"reverse");
            w.TrackSort(p+new Vector(0,148));
            Checks.Snapshot(w,Path.Combine(output,"drag.png"));
            Checks.Require(!w.ReleaseSort(new Point(-55,p.Y+150)) && w.db.Items[0].Title==first,"outside cancel");
            p=start(0,false);w.TrackSort(p+new Vector(0,210));w.CancelSort();
            Checks.Require(w.press==null && w.db.Items[0].Title==first,"capture cancellation");
            p=start(0,false);
            Checks.Require(!w.ReleaseSort(p+new Vector(0,212)),"fast release must not copy");
            layout();
            Checks.Require(w.db.Items[4].Title==first && w.db.Items[1].Title=="第一张","move across two replies");
            w.ChangeTab(true);p=start(2,true);
            Checks.Require(!w.ReleaseSort(p-new Vector(0,205)),"image drag must not copy");
            w.saveDelay.Stop();w.SaveLayout();
            var saved=files.Read();
            Checks.Require(saved.Items[1].Title=="第三张" && saved.Items[3].Title=="第一张" &&
                saved.Items[4].Title==first && saved.Items[0].Title==second,"independent persisted orders");
            w.ChangeTab(false);
            for(int i=0;i<60;i++)
                w.db.Items.Add(new Entry { Title="样例 "+i,Text=String.Concat(Enumerable.Repeat("可变高度的长回复\n",1+i%7)).TrimEnd() });
            w.Render(w.db);
            p=start(0,false);
            var bottom=new Point(120,w.scroller.ViewportHeight-1);
            w.TrackSort(bottom);
            double speed=SortSlots.Speed(bottom.Y,w.scroller.ViewportHeight);
            Checks.Require(speed>700 && SortSlots.Speed(1,w.scroller.ViewportHeight)<-700 &&
                SortSlots.Speed(100,300)==0 && SortSlots.Speed(275,300)<speed,"progressive edge speed");
            for(int i=0;i<20;i++) {w.ScrollSort(speed/60);layout();}
            Checks.Require(w.scroller.VerticalOffset>200 && w.press.Slots.Index>2,"scroll and reorder");
            w.ScrollSort(999999);layout();w.TrackSort(bottom);
            Checks.Require(w.press.Slots.Index==62,"scroll to final slot");
            w.ReleaseSort(bottom);layout();
            Checks.Require(w.db.Items.Last().Title==second,"drop at very end");
            p=start(62,true);
            w.TrackSort(new Point(150,1));w.ScrollSort(-999999);layout();
            w.ReleaseSort(new Point(150,1));layout();
            Checks.Require(w.db.Items[0].Title==second && w.scroller.VerticalOffset==0,"scroll back to first slot");
            var longReply=w.db.Items[0];
            longReply.Text=String.Concat(Enumerable.Repeat("很长的话术内容\n",35));
            w.Render(w.db);layout();
            var longCard=(Border)((SortPanel)w.scroller.Content).Children[0];
            double fullHeight=longCard.ActualHeight;
            w.scroller.ScrollToVerticalOffset(215);layout();
            p=new Point(150,92);
            w.Arm(longCard,longReply,false,p);
            w.TrackSort(p+new Vector(0,15));layout();
            Checks.Require(longCard.ActualHeight<60 && fullHeight>600,"collapse long reply");
            w.CancelSort();layout();
            Checks.Require(longCard.ActualHeight==fullHeight && Math.Abs(w.scroller.VerticalOffset-215)<1,"restore cancelled long reply");
            w.scroller.ScrollToHome();layout();
            p=start(0,true);w.TrackSort(p+new Vector(0,110));layout();
            w.ReleaseSort(p+new Vector(0,110));layout();
            Checks.Require(w.db.Items.Where(i=>!i.IsImage).ElementAt(1)==longReply && longCard.ActualHeight==fullHeight,"restore moved long reply");
            w.saveDelay.Stop();
        }
    }
}
