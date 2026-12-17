using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms=System.Windows.Forms;

namespace BearReply
{
    // Slot positions use layout coordinates, independent of the animated card positions.
    internal sealed class SortSlots
    {
        readonly double[] tops;
        public readonly int Origin;
        public int Index { get; private set; }
        public double Top { get { return tops[Index]; } }
        public double Start { get { return tops[Origin]; } }
        public SortSlots(double[] positions,int origin)
        {
            tops=positions;Origin=Index=origin;
        }
        public void Move(double y)
        {
            // A small dead band keeps a stationary hand from swapping two cards repeatedly.
            while(Index+1<tops.Length && y>(tops[Index]+tops[Index+1])/2+3) Index++;
            while(Index>0 && y<(tops[Index-1]+tops[Index])/2-3) Index--;
        }
        public double Shift(int card,double step)
        {
            if(card>Origin && card<=Index) return -step;
            if(card<Origin && card>=Index) return step;
            return 0;
        }
        public static double Speed(double y,double height)
        {
            double edge=Math.Min(52,height*0.24);
            if(edge<=0) return 0;
            double ratio=1-Math.Max(0,Math.Min(y,height-y))/edge;
            if(ratio<=0) return 0;
            return (y<height/2?-1:1)*(85*ratio+705*ratio*ratio);
        }
    }

    internal sealed class SortPanel : StackPanel
    {
        Rect slot=Rect.Empty;
        public void ShowSlot(Rect value)
        {
            slot=value;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if(slot.IsEmpty) return;
            var pen=new Pen(Look.B("#72BCA7"),1.5) { DashStyle=new DashStyle(new double[]{4,3},0) };
            dc.DrawRoundedRectangle(Look.B("#DDF1EA"),pen,slot,12,12);
        }
    }

    internal sealed partial class FloatWindow
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int button);
        sealed class CardPress
        {
            public Entry Item;
            public Border Card;
            public SortPanel List;
            public TextBlock FoldedBody;
            public Point Start,Last;
            public bool Handle,Outside,SuppressClick;
            public SortSlots Slots;
            public double Offset,OriginalOffset,Step,LastFrame,ScrollGoal;
            public long ReleasedAt=-1;
            public readonly Stopwatch Clock=Stopwatch.StartNew();
            public bool Active { get { return Slots!=null; } }
        }
        CardPress press;
        bool ignoreRightClick;

        void BindSort(Border card,Entry item,Button edit,Border handle,Action click)
        {
            card.RenderTransform=new TranslateTransform();
            card.MouseLeftButtonDown+=(s,e)=>{
                if(busy || dialog || edit.IsMouseOver || press!=null) return;
                Point point=e.GetPosition(scroller);
                bool grip=handle.IsMouseOver;
                if(!card.CaptureMouse()) return;
                Arm(card,item,grip,point);
                CompositionTarget.Rendering+=SortFrame;
                e.Handled=true;
            };
            card.MouseMove+=(s,e)=>{
                if(press==null || press.Card!=card) return;
                TrackSort(e.GetPosition(scroller));
                e.Handled=true;
            };
            card.MouseLeftButtonUp+=(s,e)=>{
                if(press==null || press.Card!=card) return;
                e.Handled=true;
                Point point=e.GetPosition(scroller);
                bool inside=new Rect(card.RenderSize).Contains(e.GetPosition(card));
                if(ReleaseSort(point) && inside && !edit.IsMouseOver) click();
            };
            card.LostMouseCapture+=(s,e)=>{if(press!=null && press.Card==card) CancelSort();};
            card.PreviewMouseWheel+=(s,e)=>{
                if(press==null) return;
                e.Handled=true;
                if(press.Active) ScrollSort(-e.Delta*0.65);
            };
        }

        void Arm(Border card,Entry item,bool handle,Point point)
        {
            press=new CardPress {Card=card,Item=item,List=(SortPanel)card.Parent,
                Start=point,Last=point,Handle=handle,Offset=scroller.VerticalOffset,
                OriginalOffset=scroller.VerticalOffset,ScrollGoal=scroller.VerticalOffset};
        }

        // A non-activating window can miss MouseUp after the pointer leaves its bounds.
        // Only poll during this specific press, and never turn a missed release into a copy.
        void SortFrame(object sender,EventArgs e)
        {
            var p=press;
            if(p==null) return;
            if(!p.Card.IsMouseCaptured || !IsVisible) {CancelSort();return;}
            var pos=Forms.Control.MousePosition;
            var point=scroller.PointFromScreen(new Point(pos.X,pos.Y));
            if(GetAsyncKeyState(Forms.SystemInformation.MouseButtonsSwapped?2:1)>=0)
            {
                // Give the queued WPF MouseUp priority over the outside-window fallback.
                if(p.ReleasedAt<0) p.ReleasedAt=p.Clock.ElapsedMilliseconds;
                if(p.Clock.ElapsedMilliseconds-p.ReleasedAt<45) return;
                if(p.Active) ReleaseSort(point);
                else CancelSort();
                return;
            }
            p.ReleasedAt=-1;
            if(point!=p.Last) TrackSort(point);
            double now=p.Clock.Elapsed.TotalSeconds;
            double dt=Math.Min(0.04,now-p.LastFrame);
            p.LastFrame=now;
            if(!p.Active || p.Outside) return;
            double speed=SortSlots.Speed(point.Y,scroller.ViewportHeight);
            if(speed!=0 && (speed*(point.Y-p.Start.Y)>0 || Math.Abs(point.Y-p.Start.Y)>45))
                ScrollSort(speed*dt);
        }

        void ScrollSort(double delta)
        {
            var p=press;
            double goal=Clamp(p.ScrollGoal+delta,0,scroller.ScrollableHeight);
            if(goal==p.ScrollGoal) return;
            p.ScrollGoal=goal;
            scroller.ScrollToVerticalOffset(goal);
        }

        static void Slide(Border card,double to,bool animate)
        {
            var move=(TranslateTransform)card.RenderTransform;
            double from=move.Y;
            if(!move.HasAnimatedProperties && from==to) return;
            move.BeginAnimation(TranslateTransform.YProperty,null);
            move.Y=to;
            if(!animate || Math.Abs(from-to)<0.5 || !SystemParameters.ClientAreaAnimation) return;
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(105)){
                EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseOut },FillBehavior=FillBehavior.Stop
            });
        }

        void BeginSort(CardPress p)
        {
            ResetFeedback();
            // Long replies can otherwise hide the entire drop target. Fold once and
            // keep the title under the grab point, even when starting midway through the text.
            if(!p.Item.IsImage && p.Card.ActualHeight>scroller.ViewportHeight*0.74)
            {
                p.FoldedBody=(TextBlock)((StackPanel)p.Card.Child).Children[1];
                p.FoldedBody.Visibility=Visibility.Collapsed;
                p.Offset=VisualTreeHelper.GetOffset(p.Card).Y-p.Start.Y+23;
                scroller.ScrollToVerticalOffset(Math.Max(0,p.Offset));
                scroller.UpdateLayout();
                p.ScrollGoal=scroller.VerticalOffset;
            }
            int origin=p.List.Children.IndexOf(p.Card);
            var positions=new double[p.List.Children.Count];
            for(int i=0;i<positions.Length;i++)
            {
                var card=(Border)p.List.Children[i];
                // Ignore any remaining settle animation from a previous fast drop.
                Slide(card,0,false);
                double y=VisualTreeHelper.GetOffset(card).Y;
                positions[i]=i<=origin?y:y+card.ActualHeight-p.Card.ActualHeight;
            }
            p.Slots=new SortSlots(positions,origin);
            p.Step=p.Card.ActualHeight+8;
            Panel.SetZIndex(p.Card,2);
            p.Card.Tag="drag";p.Card.Cursor=Cursors.SizeNS;
            p.Card.Background=Look.B("#E9FBF4");p.Card.BorderBrush=Look.B(Look.Accent);
            tip.Visibility=Visibility.Collapsed;status.Visibility=Visibility.Visible;
            ShowPosition(p);
        }

        void ShowPosition(CardPress p)
        {
            p.List.ShowSlot(new Rect(2,p.Slots.Top+2,p.Card.ActualWidth-4,p.Card.ActualHeight-4));
            status.Foreground=Look.B(p.Outside?Look.Red:Look.Green);
            status.Text=p.Outside?"松开取消排序":"第 "+(p.Slots.Index+1)+" / "+p.List.Children.Count+" 位 · 松手放下 · 右键取消";
        }

        void TrackSort(Point point)
        {
            var p=press;
            p.Last=point;
            double dy=point.Y-p.Start.Y;
            if(!p.Active)
            {
                if(Math.Abs(point.X-p.Start.X)>9 || Math.Abs(dy)>5) p.SuppressClick=true;
                if(Math.Abs(dy)<(p.Handle?3:6) || p.List.Children.Count<2) return;
                BeginSort(p);
            }
            bool wasOutside=p.Outside;
            p.Outside=point.X< -20 || point.X>scroller.ActualWidth+20 ||
                point.Y< -64 || point.Y>scroller.ViewportHeight+48;
            int before=p.Slots.Index;
            double top=p.Slots.Start+dy+scroller.VerticalOffset-p.Offset;
            p.Slots.Move(top);
            int after=p.Slots.Index;
            if(before!=after)
            {
                for(int i=Math.Min(before,after);i<=Math.Max(before,after);i++)
                {
                    if(i==p.Slots.Origin) continue;
                    var neighbour=(Border)p.List.Children[i];
                    double target=p.Slots.Shift(i,p.Step);
                    if((double)neighbour.RenderTransform.GetAnimationBaseValue(TranslateTransform.YProperty)!=target)
                        Slide(neighbour,target,true);
                }
            }
            if(before!=after || p.Outside!=wasOutside) ShowPosition(p);
            double h=p.Card.ActualHeight, visible=Math.Min(42,scroller.ViewportHeight/2);
            double y=Clamp(top,scroller.VerticalOffset-h+visible,scroller.VerticalOffset+scroller.ViewportHeight-visible);
            ((TranslateTransform)p.Card.RenderTransform).Y=y-p.Slots.Start;
        }

        bool ReleaseSort(Point point)
        {
            TrackSort(point);
            var p=press;
            bool copy=!p.Active && !p.Handle && !p.SuppressClick;
            EndSort(p,!p.Outside);
            return copy;
        }

        void CancelSort()
        {
            if(press!=null) EndSort(press,false);
        }

        void EndSort(CardPress p,bool commit)
        {
            press=null;
            CompositionTarget.Rendering-=SortFrame;
            if(p.Card.IsMouseCaptured) p.Card.ReleaseMouseCapture();
            if(!p.Active)
            {
                if(commit && p.Handle) Feedback("按住六点手柄，上下拖动排序",false);
                return;
            }
            var list=p.List;
            int from=p.Slots.Origin,to=p.Slots.Index;
            bool changed=commit && from!=to;
            list.ShowSlot(Rect.Empty);
            Panel.SetZIndex(p.Card,0);
            p.Card.Tag=null;p.Card.Cursor=Cursors.Hand;
            p.Card.Background=Look.B(Look.White);p.Card.BorderBrush=Look.B(Look.Line);
            // Offset the final layout change once. Neighbours then settle from their visible positions.
            for(int i=Math.Min(from,to);i<=Math.Max(from,to);i++)
            {
                var card=(Border)list.Children[i];
                var move=(TranslateTransform)card.RenderTransform;
                double shift=i==from?p.Slots.Top-p.Slots.Start:p.Slots.Shift(i,p.Step);
                double delta=move.Y-(changed?shift:0);
                Slide(card,delta,false);
                Slide(card,0,Math.Abs(delta)<=scroller.ViewportHeight);
            }
            if(changed)
            {
                db.Place(p.Item,p.Item,to);
                int last=list.Children.Count-1;
                ((Border)list.Children[last]).Margin=new Thickness(0,0,0,8);
                list.Children.RemoveAt(from);list.Children.Insert(to,p.Card);
                ((Border)list.Children[last]).Margin=new Thickness(0);
            }
            if(p.FoldedBody!=null)
            {
                p.FoldedBody.Visibility=Visibility.Visible;
                if(changed) scroller.ScrollToVerticalOffset(Math.Max(0,p.Slots.Top-4));
            }
            if(!commit || (!changed && p.FoldedBody!=null)) scroller.ScrollToVerticalOffset(p.OriginalOffset);
            ResetFeedback();
            if(changed) Feedback("已移至第 "+(to+1)+" 位",false);
            else if(!commit) Feedback("已取消排序",false);
            if(changed) {saveDelay.Stop();saveDelay.Start();}
        }
    }
}
