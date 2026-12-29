using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace StockFloat
{
    internal static class OpeningSchedule
    {
        // SSE annual closure notices 20251222_10802507 and 20261223_10841920.
        // Weekends (including make-up workdays) are always excluded.
        static readonly int[,] Closures = {
            {20260101,20260103}, {20260215,20260223}, {20260404,20260406}, {20260501,20260505},
            {20260619,20260621}, {20260925,20260927}, {20261001,20261007},
            {20270101,20270103}, {20270205,20270213}, {20270403,20270405}, {20270501,20270505},
            {20270609,20270609}, {20270915,20270915}, {20271001,20271007}
        };
        public static int DateKey(DateTime now)
        {
            return now.Year*10000+now.Month*100+now.Day;
        }
        public static bool Due(Preferences settings, DateTime beijing)
        {
            if (!settings.OpeningReminder || Trading.Minute(beijing)!=570 || !Trading.Weekday(beijing)) return false;
            int day=DateKey(beijing);
            if (settings.LastOpeningDate==day) return false;
            for (int i=0;i<Closures.GetLength(0);i++)
                if (day>=Closures[i,0] && day<=Closures[i,1]) return false;
            return true;
        }
        public static TimeSpan Delay(DateTime beijing)
        {
            // Recheck the wall clock after sleep or a clock correction, align the last tick to 09:30.
            var until=beijing.Date.AddMinutes(570)-beijing;
            if (until<=TimeSpan.Zero || until>TimeSpan.FromMinutes(1)) return TimeSpan.FromMinutes(1);
            return TimeSpan.FromMilliseconds(Math.Max(100,until.TotalMilliseconds));
        }
    }

    internal sealed partial class Desk
    {
        readonly DispatcherTimer reminderClock = new DispatcherTimer();
        readonly DispatcherTimer cueTimeout = new DispatcherTimer { Interval=TimeSpan.FromSeconds(4) };
        Popup cue;

        void StartReminder()
        {
            reminderClock.Tick += (s,e)=>CheckOpening(Trading.Now);
            cueTimeout.Tick += (s,e)=>HideCue();
            ScheduleReminder();
        }
        void ScheduleReminder()
        {
            reminderClock.Stop();
            if (!opt.OpeningReminder || handle==IntPtr.Zero || closing) return;
            reminderClock.Interval=TimeSpan.FromMilliseconds(100);
            reminderClock.Start();
        }
        void ToggleReminder()
        {
            opt.OpeningReminder=!opt.OpeningReminder;
            if (!opt.OpeningReminder) HideCue();
            Changed();
            ScheduleReminder();
        }
        void CheckOpening(DateTime now)
        {
            if (closing || !opt.OpeningReminder) return;
            reminderClock.Interval=OpeningSchedule.Delay(now);
            if (!OpeningSchedule.Due(opt,now)) return;
            ShowCue();
            opt.LastOpeningDate=OpeningSchedule.DateKey(now);
            dirty=true;
            Save(); // The quote window's normal save timer is stopped while hidden.
        }
        static Face CueFace()
        {
            // No text, application icon, title bar or market data in this independent surface.
            return new Face { Width=108,Height=48,Focusable=false,IsHitTestVisible=false,Paint=dc=>{
                dc.DrawRoundedRectangle(Fade(Hex(0x101820),.16),null,new Rect(1,3,106,44),22,22);
                dc.DrawRoundedRectangle(Fade(Hex(0x18252f),.98),Stroke(Hex(0x475963),1),
                    new Rect(1.5,1.5,105,43),21.5,21.5);
                var center=new Point(54,23);
                var light=Hex(0x87ede0);
                dc.DrawEllipse(Fade(light,.12),null,center,12,12);
                dc.DrawEllipse(null,Stroke(Fade(light,.40),1),center,9,9);
                dc.DrawEllipse(light,null,center,5,5);
                dc.DrawEllipse(Hex(0x99b3bf),null,new Point(29,23),3,3);
                dc.DrawEllipse(Hex(0x99b3bf),null,new Point(79,23),3,3);
            }};
        }
        void ShowCue()
        {
            if (closing) return;
            if (cue==null)
                cue=new Popup { Placement=PlacementMode.Absolute,AllowsTransparency=true,
                    StaysOpen=true,Focusable=false,IsHitTestVisible=false,Child=CueFace() };
            var work=SystemParameters.WorkArea;
            var face=(FrameworkElement)cue.Child;
            cue.HorizontalOffset=work.Right-face.Width-20;
            cue.VerticalOffset=work.Bottom-face.Height-20;
            cue.IsOpen=true;
            cueTimeout.Stop();
            cueTimeout.Start();
        }
        void HideCue()
        {
            cueTimeout.Stop();
            if (cue!=null) cue.IsOpen=false;
        }
    }
}
