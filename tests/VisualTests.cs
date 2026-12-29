using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace StockFloat
{
    internal sealed partial class Desk
    {
        int checks;
        void Assert(bool ok, string help)
        {
            if (!ok) throw new Exception(help);
            ++checks;
        }
        static string output;
        static string testStartup;
        RenderTargetBitmap Image(string name, double scale=1.5, Brush background=null)
        {
            var root = (FrameworkElement)Content;
            ((System.Windows.Controls.Grid)root).Background=background;
            Redraw();
            root.Width=Width;
            root.Height=Height;
            var size=new Size(Width, Height);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)(Width*scale),(int)(Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream=File.Create(Path.Combine(output, name+".png"))) encoder.Save(stream);
            return bitmap;
        }
        void ClickAt(double x,double y)
        {
            mouse = new Point(x,y);
            var hit = FindHit(mouse);
            Assert(hit!=null && hit.Run!=null, "Invalid button at "+mouse);
            hit.Run();
            ClearHover();
        }
        void SearchChecks()
        {
            entry.Text="中证";
            Image("search");
            Assert(matches.Count>=2 && matches.Any(m=>m.Code=="sh000905"),"local name matches");
            var target=matches[1];
            ClickAt(308,179);
            Assert(opt.Selected==target.Code && opt.Symbols.Length==5 && NameOf(feed.Current)==target.Name,"add from search result");
            Image("search-added");
            ClickAt(255,71);
            Assert(!Searching,"clear search");
            RemoveStock(target.Code);
            entry.Text="000001";
            MoveMatch(1);
            Assert(matches[matchIndex].Code=="sh000001","choose Shanghai index");
            AddStocks();
            Assert(opt.Selected=="sh000001" && opt.Symbols.Length==4,"select existing alternate market");
            entry.Text="gzmt";
            AddStocks();
            Assert(opt.Selected=="sh600519","pinyin selection");
            entry.Text="贵州茅台";
            AddStocks();
            Assert(opt.Symbols.Length==5 && opt.Selected=="sh600519","deduplicate");
            RemoveStock("sh600519");
            entry.Text="0";
            MoveMatch(12);
            Assert(matchIndex==12 && matchOffset==4,"keyboard navigation and scrolling");
            entry.Text="不存在的股票名称";
            Assert(matches.Count==0 && matchIndex==0 && matchOffset==0,"no stale result");
            AddStocks();
            Assert(opt.Symbols.Length==4,"reject unknown name");
            entry.Clear();
            flash=null;
        }
        static int PeakAlpha(BitmapSource bitmap, int x, int y, int w, int h)
        {
            var pixels = new byte[w*h*4];
            bitmap.CopyPixels(new Int32Rect(x,y,w,h),pixels,4*w,0);
            int peak = 0;
            for(int i=3;i<pixels.Length;i+=4) peak=Math.Max(peak,(int)pixels[i]);
            return peak;
        }
        void CheckForeground(string name)
        {
            // With a clear background even outlines and overlapping chart strokes fade as one group.
            opt.Alpha=0;
            foreach (int opacity in new[]{100,50,0})
            {
                opt.ContentAlpha=opacity;
                var view=Image(name+"-"+opacity,1);
                int expected = (int)Math.Round(1+254*opacity/100.0);
                int text=Mini ? PeakAlpha(view,20,opt.MiniRows>1 ? 32 : 5,67,18) : PeakAlpha(view,14,51,140,64);
                Assert(Math.Abs(text-expected)<=3, name+" text opacity "+opacity+" actual "+text);
                Assert(PeakAlpha(view,3,21,2,3)==1,name+" background unchanged");
                int all=PeakAlpha(view,0,0,view.PixelWidth,view.PixelHeight);
                Assert(Math.Abs(all-expected)<=3,name+" no opaque foreground left at "+opacity+" actual "+all);
            }
            opt.ContentAlpha=100;
            opt.Alpha=92;
        }
        void OpacityChecks()
        {
            ClickAt(SliderLeft+SliderWidth*.5,97);
            EndSlide();
            Assert(opt.ContentAlpha==50 && opt.Alpha==92,"content slider independent");
            ClickAt(SliderLeft+SliderWidth*.70,65);
            EndSlide();
            Assert(opt.ContentAlpha==50 && opt.Alpha==70,"background slider independent");
            Image("settings-opacity");
            ClickAt(SliderLeft-5,97);
            mouse=new Point(SliderLeft+SliderWidth+30,65);
            Slide();
            Assert(opt.ContentAlpha==100 && opt.Alpha==70,"drag keeps its original slider and clips above 100");
            mouse=new Point(SliderLeft-30,65);
            Slide();
            EndSlide();
            Assert(opt.ContentAlpha==0 && opt.Alpha==70,"drag clips below zero");
            ClickAt(SliderLeft,65);
            EndSlide();
            var settings=Image("settings-zero",1);
            Assert(opt.Alpha==0 && opt.ContentAlpha==0 && PeakAlpha(settings,15,50,300,50)==255,"settings remain legible");
            ClickAt(210,481);
            var home=Image("invisible",1);
            Assert(page=="home" && PeakAlpha(home,0,0,home.PixelWidth,home.PixelHeight)==1,"both sliders zero");
            ClickAt(282,21);
            Assert(page=="settings","settings still accessible when clear");
            Image("settings-recover",1);
            ClickAt(267,22);
            Assert(opt.Alpha==92 && opt.ContentAlpha==100,"restore both opacities");
            Assert(!AdjustOpacity(ModifierKeys.None,1) && !AdjustOpacity(ModifierKeys.Shift,1),"scroll without Ctrl reserved");
            Assert(AdjustOpacity(ModifierKeys.Control|ModifierKeys.Shift,1) && opt.ContentAlpha==95 && opt.Alpha==92,"Ctrl+Shift changes only content");
            Assert(AdjustOpacity(ModifierKeys.Control,-1) && opt.ContentAlpha==95 && opt.Alpha==97,"Ctrl changes only background");
            ClickAt(267,22);
            Image("settings");
        }
        void PointerEvent(bool enter)
        {
            RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount) {
                RoutedEvent = enter ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent
            });
        }
        void CheckHoverPage(string name)
        {
            PointerEvent(true);
            var full=Image("hover-"+name+"-in",1);
            Assert(!HoverHidden && hits.Count>0 && PeakAlpha(full,0,0,full.PixelWidth,full.PixelHeight)>100,name+" on entry");
            face.ToolTip=tip;
            tipText="hover";
            Notify("临时消息");
            PointerEvent(false);
            var blank=Image("hover-"+name+"-out",1);
            Assert(HoverHidden && hits.Count==0 && face.ToolTip==null && tipText==null,name+" no leaked tooltip or controls");
            Assert(PeakAlpha(blank,0,0,blank.PixelWidth,blank.PixelHeight)==1 &&
                PeakAlpha(blank,blank.PixelWidth/2,blank.PixelHeight/2,1,1)==1,name+" only a hit surface remains");
            if (page=="list") Assert(entry.Visibility==Visibility.Collapsed,"hide search field");
            flash=null;
            PointerEvent(true);
            var again=Image("hover-"+name+"-back",1);
            Assert(!HoverHidden && hits.Count>0 && PeakAlpha(again,0,0,again.PixelWidth,again.PixelHeight)>100,name+" on re-entry");
        }
        void HoverChecks()
        {
            Assert(!opt.HoverOnly,"default hover setting");
            ClickAt(32,161);
            PointerEvent(false);
            Image("settings-hover");
            Assert(opt.HoverOnly && !HoverHidden,"settings always visible");
            ClickAt(210,481);
            Assert(HoverHidden,"start with cursor outside");
            opt.Alpha=25;
            opt.ContentAlpha=65;
            CheckHoverPage("home");
            Assert(opt.Alpha==25 && opt.ContentAlpha==65,"hover does not change opacity");
            ClickAt(205,342);
            CheckHoverPage("advice");
            ClickAt(190,488);
            ToggleMini();
            CheckHoverPage("single");
            opt.MiniCount=3;
            ResizeDesk();
            CheckHoverPage("multi");
            opt.MiniCount=1;
            ToggleMini();
            Page("list");
            entry.Text="茅台";
            CheckHoverPage("list");
            Assert(entry.Visibility==Visibility.Visible && entry.Text=="茅台","return to existing search");
            PointerEvent(false);
            Page("settings");
            Image("settings-hover-recover");
            ClickAt(265,161);
            Assert(!opt.HoverOnly,"entire row can turn off hover");
            ClickAt(267,22);
            ClickAt(210,481);
            var normal=Image("hover-disabled",1);
            Assert(!HoverHidden && PeakAlpha(normal,15,50,300,50)>200,"unchecking restores persistent display");
            ClickAt(282,21);
            Image("settings");
        }
        void OpeningChecks()
        {
            var opening = new DateTime(2026,12,29,9,30,0);
            Assert(!OpeningSchedule.Due(opt,opening),"disabled at opening by default");
            Assert(startupState==StartupState.Off && !File.Exists(startupLink.LinkPath),"no shortcut by default");
            ClickAt(32,193);
            Assert(startupState==StartupState.On && File.Exists(startupLink.LinkPath),"create startup link in isolated folder: "+startupState+" "+flash);
            var moved=new StartupShortcut(testStartup,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FeedTests.exe"));
            Assert(moved.Read()==StartupState.PreviousVersion,"different executable needs explicit selection");
            Assert(moved.Set(true)==StartupState.On,"rebind in test startup folder");
            ReadStartup();
            Assert(startupState==StartupState.PreviousVersion,"report outdated shortcut");
            ClickAt(32,193);
            Assert(startupLink.Read()==StartupState.On,"bind back to selected version");
            ClickAt(32,225);
            Assert(opt.OpeningReminder && !reminderClock.IsEnabled,"offline test does not arm a desktop timer");
            Image("settings-startup");
            Assert(OpeningSchedule.Due(opt,opening),"09:30 is due");
            Assert(OpeningSchedule.Due(opt,opening.AddSeconds(59)),"grace period within opening minute");
            Assert(!OpeningSchedule.Due(opt,opening.AddSeconds(-1)) && !OpeningSchedule.Due(opt,opening.AddMinutes(-15)),"auction is too early");
            Assert(!OpeningSchedule.Due(opt,opening.AddMinutes(1)) && !OpeningSchedule.Due(opt,opening.Date.AddHours(13)),"no late or lunch alert");
            Assert(OpeningSchedule.Delay(opening.AddMilliseconds(-1250)).TotalMilliseconds==1250,"timer aligns with opening");
            opt.LastOpeningDate=OpeningSchedule.DateKey(opening);
            Assert(!OpeningSchedule.Due(opt,opening) && OpeningSchedule.Due(opt,opening.AddDays(1)),"once per trading day");
            opt.LastOpeningDate=0;
            foreach(int key in new[]{20260101,20260220,20260406,20260505,20260619,20260925,20261007,
                20270101,20270205,20270212,20270405,20270505,20270609,20270915,20271007,20270131,20270214,20270508})
                Assert(!OpeningSchedule.Due(opt,new DateTime(key/10000,(key/100)%100,key%100,9,30,0)),"closed "+key);
            Assert(OpeningSchedule.Due(opt,new DateTime(2027,1,4,9,30,0)) && OpeningSchedule.Due(opt,new DateTime(2027,2,15,9,30,0)),"first day after holidays");
            ClickAt(179,225);
            Assert(!opt.OpeningReminder && startupLink.Read()==StartupState.On,"independent switches");
            ClickAt(179,193);
            Assert(!File.Exists(startupLink.LinkPath) && startupState==StartupState.Off,"remove only the test link");
            File.WriteAllText(startupLink.LinkPath,"other");
            Assert(startupLink.Set(true)!=StartupState.On && File.ReadAllText(startupLink.LinkPath)=="other","don't overwrite unrelated files");
            File.Delete(startupLink.LinkPath);
            Image("settings");
        }
        void ColorChecks()
        {
            var red=Up;
            var green=Down;
            Assert(red.Color.R>red.Color.G && green.Color.G>green.Color.R,"default colors");
            ClickAt(292,433);
            Assert(opt.GreenUp && Up==green && Down==red,"invert colors");
            Image("settings-inverted");
            foreach(bool light in new[]{false,true})
            foreach(int alpha in new[]{0,92})
            {
                opt.Light=light;
                opt.Alpha=alpha;
                Assert(Gain(new Quote{Price=12,Open=11,Previous=11,Time=DateTime.Now})==Up &&
                    Gain(new Quote{Price=9,Open=10,Previous=10,Time=DateTime.Now})==Down,"inverted quote color");
                Assert(AdviceColor(new Guidance{Tone=1})==Up && AdviceColor(new Guidance{Tone=-1})==Down,"follow price color");
                Assert(AdviceColor(new Guidance{Title="暂缓加仓"})==Gold,"avoid false buy highlight");
            }
            opt.Light=false;
            opt.Alpha=92;
            ClickAt(157,433);
            Assert(!opt.GreenUp && Up==red && Down==green,"restore colors");
        }
        void SignalPreview()
        {
            // Synthetic input for typography checks only. This test is excluded from StockFloat.exe.
            var buy=Enumerable.Range(0,95).Select(i=>100+.04*i+Math.Sin(i*2*Math.PI/13))
                .Select(v=>new Bar{Close=v,High=v,Low=v,Open=v}).ToList();
            var sell=buy.Select(b=>200-b.Close).Select(v=>new Bar{Close=v,High=v,Low=v,Open=v}).ToList();
            var sample=new[]{ Guidance.Evaluate(buy,"MA",true,false),Guidance.Evaluate(buy,"MA",true),
                Guidance.Evaluate(sell,"MA",true,false),Guidance.Evaluate(sell,"MA",true) };
            Assert(!sample[0].Strong && sample[1].Strong && !sample[2].Strong && sample[3].Strong,"both intensity levels");
            flash=null;
            mouse=new Point(-1,-1);
            opt.Alpha=100;
            Width=470; Height=305;
            face.Paint=(dc)=>{
                canvas=dc;
                hits.Clear();
                Box(0,0,470,305,13,Base);
                Txt("模拟信号示例",16,21,14,Ink,true);
                Txt(opt.GreenUp ? "绿涨红跌" : "红涨绿跌",354,21,12,Muted,false,-1);
                Txt("迷你窗",419,21,12,Muted,true,1);
                for (int i=0; i<4; i++)
                {
                    canvas.PushTransform(new TranslateTransform(0,43+65*i-326));
                    DrawAdvice(sample[i],sample[i].Strong ? "日 K · 收盘" : "日 K · 盘中试算",i<2?"均线多头排列":"均线空头排列");
                    canvas.Pop();
                    canvas.PushTransform(new TranslateTransform(369,38+65*i));
                    MiniSignal(sample[i],0,76);
                    canvas.Pop();
                }
            };
            opt.GreenUp=false;
            Image("signals");
            opt.GreenUp=true;
            Image("signals-inverted");
            opt.Light=true;
            Image("signals-light");
        }
        void OffScreen(bool live)
        {
            if (live)
            {
                var quotes = Market.FetchQuotes(opt.Symbols);
                foreach (var item in feed.Stocks.Values)
                {
                    item.Update(quotes[item.Code]);
                    Console.WriteLine("{0} {1} {2:0.00} {3:yyyy-MM-dd HH:mm:ss}", item.Code,item.Last.Name,item.Last.Price,item.Last.Time);
                }
                foreach (var item in feed.Stocks.Values)
                {
                    item.Cache.Minutes = Market.FetchMinutes(item.Code);
                    item.Cache.Daily = Market.FetchDaily(item.Code);
                }
                var next=Market.FetchQuotes(opt.Symbols);
                foreach (var item in feed.Stocks.Values)
                {
                    var last=next[item.Code];
                    item.Update(last);
                    if(!Trading.Traded(last) || !Trading.Active(Trading.Now) || Trading.Minute(last.Time)<570) continue;
                    var current=item.Bars(false).Last();
                    Console.WriteLine("Latest {0} {1:HH:mm:ss} {2} -> minute {3:HH:mm} {4}",item.Code,last.Time,last.Price,current.Time,current.Close);
                    Assert(current.Time.Date==last.Time.Date && current.Close==last.Price,"minute follows newest quote");
                }
                foreach (var item in feed.Stocks.Values) item.Persist(true);
            }
            foreach (var item in feed.Stocks.Values)
            {
                item.Received = item.Last!=null;
                item.GotDaily = item.Cache.Daily.Count>0;
                item.GotMinutes = item.Cache.Minutes.Count>0;
                Console.WriteLine(item.Code+" minute samples "+item.Bars(false).Count+" daily "+item.Bars(true).Count);
            }
            Assert(feed.Current.Bars(false).Count > 1 && feed.Current.Bars(true).Count > 34,"Expected valid time series");
            var friday=new DateTime(2026,12,25);
            var sample=new Quote { Time=friday.AddHours(15), Price=10, Open=11 };
            Assert(RecentSession(sample,friday.AddDays(1)), "Friday close can be reviewed Saturday");
            Assert(!RecentSession(sample,friday.AddDays(3).AddHours(10)), "Prior quote blocked during active session");
            sample.Time=friday.AddHours(10);
            Assert(!RecentSession(sample,friday.AddDays(1)), "Prior intraday quote cannot masquerade as close");
            Assert(!RecentSession(sample,sample.Time.AddSeconds(31)), "Do not give action on stale data");
            feed.Current.MinuteError="测试历史中断";
            Assert(Assess(feed.Current,feed.Current.Bars(false),opt.Mode).Title=="等待确认","history missing guidance suppressed");
            feed.Current.MinuteError=null;
            Image("intraday");
            Image("actual",1);
            CheckForeground("main-opacity");
            opt.ShowSignals=true;
            Image("signals-enabled");
            ClickAt(205,341);
            Assert(page=="advice","open advice rationale");
            Image("rationale");
            ClickAt(190,488);
            Image("rationale-back");
            ClickAt(331,65);
            Assert(opt.Daily,"daily switch");
            Image("daily");
            ClickAt(115,306);
            Assert(opt.Mode=="MACD","MACD selector");
            Image("macd");
            ClickAt(317,363);
            Image("macd-reason");
            ClickAt(190,488);
            Image("macd-back");
            mouse=new Point(310,184);
            Redraw();
            Image("hover");
            ClearHover();
            ClickAt(188,307);
            Assert(opt.Mode=="RSI","RSI selector");
            Image("rsi");
            ClickAt(245,307);
            Assert(opt.Mode=="BOLL","BOLL selector");
            opt.Light=true;
            Image("boll");
            ClickAt(320,307);
            Assert(opt.Mode=="KDJ","KDJ selector");
            Image("kdj");
            ClickAt(275,62);
            opt.Light=false;
            Image("minute-kdj");
            ClickAt(315,20);
            Assert(Mini,"compact");
            Image("mini");
            CheckForeground("single-opacity");
            ClickAt(243,23);
            Image("back");
            ClickAt(282,21);
            Assert(page=="settings","settings");
            Image("settings");
            OpacityChecks();
            HoverChecks();
            if(live) OpeningChecks();
            ColorChecks();
            ClickAt(159,297);
            Assert(opt.Interval==1,"changing cadence");
            ClickAt(183,371);
            Assert(opt.MiniCount==3,"choose three miniature rows");
            Image("settings-3");
            ClickAt(210,481);
            Image("settings-back");
            ClickAt(315,20);
            Assert(Mini && Height==158 && opt.VisibleSymbols().Length==3,"three miniature rows");
            Image("mini-3");
            CheckForeground("mini-opacity");
            opt.GreenUp=true;
            Image("mini-inverted");
            opt.GreenUp=false;
            opt.Daily=true;
            Image("mini-daily");
            opt.Daily=false;
            opt.MiniCount=8;
            ResizeDesk();
            Assert(opt.MiniRows==4 && Height==200,"limit rows to actual watchlist");
            Image("mini-4");
            Step(-1);
            Assert(opt.VisibleSymbols()[0]=="sh000300" && opt.VisibleSymbols()[1]=="sh000001","mini rollover");
            Step(1);
            opt.Alpha=0;
            Assert(ClearMode && Ink.Color.R<10 && Ink.Color.G<10,"black quotes");
            Image("mini-white",1.5,Brushes.White);
            opt.ContentAlpha=50;
            Image("mini-faded",1.5,Brushes.White);
            opt.ContentAlpha=100;
            Image("mini-dark",1.5,Hex(0x20282f));
            Image("mini-transparent",1);
            ClickAt(243,14);
            Image("clear-home",1.5,Brushes.White);
            Image("clear-dark",1.5,Hex(0x20282f));
            opt.Alpha=92;
            Image("back-from-multi");
            ClickAt(317,388);
            Image("list");
            Assert(page=="list","open list");
            SearchChecks();
            entry.Text="000001,600000 000001";
            AddStocks();
            Assert(opt.Symbols.Length==6 && opt.Selected=="sz000001","add and merge");
            Reorder(4,-1);
            Assert(opt.Symbols[3]=="sz000001","move");
            RemoveStock("sz000001");
            Assert(feed.Current!=null && opt.Symbols.Length==5,"remove active stock");
            foreach (var sym in opt.Symbols) if(!Preferences.Examples.Contains(sym)) RemoveStock(sym);
            SelectStock(opt.Symbols[0]);
            Page("home");
            opt.Daily=true;
            opt.Mode="MACD";
            opt.GreenUp=true;
            Image("inverted");
            opt.Daily=false;
            opt.GreenUp=false;
            feed.Current.Error="模拟断网";
            Assert(Assess(feed.Current,feed.Current.Bars(false),opt.Mode).Title=="等待确认","offline guidance suppressed");
            Image("offline");
            opt.Alpha=0;
            Redraw();
            Image("transparent");
            Image("transparent-1x",1);
            SignalPreview();
            Console.WriteLine("Rendered views and passed {0} UI checks",checks);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hwnd);
        async void ExerciseLogin()
        {
            try
            {
                await Task.Delay(300);
                Assert(handle!=IntPtr.Zero && tray!=null && tray.Visible,"tray exists on login");
                Assert(!IsVisible && !IsWindowVisible(handle) && !feed.Enabled && !clock.IsEnabled,"start hidden without polling");
                Assert(reminderClock.IsEnabled,"reminder independent of quote refresh");
                var opening=new DateTime(2027,1,4,9,30,0);
                opt.LastOpeningDate=0;
                CheckOpening(opening.AddSeconds(-1));
                Assert(cue==null,"no early notification");
                var active=GetForegroundWindow();
                CheckOpening(opening);
                await Task.Delay(300);
                var popup=System.Windows.PresentationSource.FromVisual(cue.Child) as System.Windows.Interop.HwndSource;
                Assert(cue.IsOpen && popup!=null && IsWindowVisible(popup.Handle),"standalone cue visible while hidden");
                Assert(!IsVisible && !IsWindowVisible(handle) && !feed.Enabled && !clock.IsEnabled,"cue never reveals app");
                Assert(GetForegroundWindow()==active && GetForegroundWindow()!=popup.Handle && !cue.Focusable,"no focus theft");
                Assert(!cue.IsHitTestVisible && cue.Child is Face,"only a drawing, no text or controls");
                var mark=(FrameworkElement)cue.Child;
                var shot=new RenderTargetBitmap((int)mark.Width*2,(int)mark.Height*2,192,192,PixelFormats.Pbgra32);
                shot.Render(mark);
                Assert(PeakAlpha(shot,0,0,shot.PixelWidth,shot.PixelHeight)>220,"nonempty notification");
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(shot));
                using(var stream=File.Create(Path.Combine(output,"opening-cue.png"))) png.Save(stream);
                var saved=LocalStore.Load<Preferences>("settings");
                Assert(saved.OpeningReminder && saved.LastOpeningDate==20270104 && !OpeningSchedule.Due(saved,opening),"deduplication survives restart");
                await Task.Delay(4150);
                Assert(!cue.IsOpen && !cueTimeout.IsEnabled && !IsVisible,"cue expires by itself");
                CheckOpening(opening.AddSeconds(45));
                Assert(!cue.IsOpen,"no duplicate cue");
                ToggleReminder();
                Assert(!reminderClock.IsEnabled,"disarm while hidden");
                Reveal();
                await Task.Delay(250);
                Assert(IsVisible && IsWindowVisible(handle) && !HoverHidden && clock.IsEnabled && feed.Enabled,"manual launch restores the tray instance");
                Conceal();
                Assert(!IsVisible && !feed.Enabled && !clock.IsEnabled,"manual hide after login");
                Console.WriteLine("Login pass: {0} checks",checks);
            }
            catch(Exception ex) { Console.WriteLine(ex); Environment.ExitCode=1; }
            finally { Close(); }
        }
        async Task CheckNativeHover()
        {
            ClickAt(32,161);
            Assert(opt.HoverOnly && !HoverHidden,"native checkbox");
            ClickAt(210,481);
            await Task.Delay(150);
            // Move only the test window. The system pointer and the user's saved position stay untouched.
            double left=Left, top=Top;
            for(int i=0;i<3;i++)
            {
                bool enter=i==1;
                var cursor=System.Windows.Forms.Cursor.Position;
                Point p=PointFromScreen(new Point(cursor.X,cursor.Y));
                Left+=p.X-(enter ? Width/2 : (cursor.X>System.Windows.Forms.Screen.FromPoint(cursor).WorkingArea.Left+450 ? Width+35 : -35));
                Top+=p.Y-Height/2;
                await Task.Delay(220);
                Mouse.Synchronize();
                await Task.Delay(120);
                Console.WriteLine("Native hover: inside={0}, mouseOver={1}, masked={2}, controls={3}",enter,IsMouseOver,HoverHidden,hits.Count);
                Assert(IsMouseOver==enter && HoverHidden!=enter && (hits.Count>0)==enter,"native enter/leave "+i);
                Assert(feed.Enabled && clock.IsEnabled && IsVisible,"background updates during hover mode");
            }
            Conceal();
            Assert(!IsVisible && !feed.Enabled && !clock.IsEnabled,"explicit hide still takes priority");
            Left=left;
            Top=top;
            menu.Items.Cast<System.Windows.Forms.ToolStripItem>().First(i=>i.Text=="偏好设置").PerformClick();
            await Task.Delay(200);
            Assert(IsVisible && !HoverHidden && page=="settings","tray opens preferences outside hover area");
        }
        async void ExerciseNative()
        {
            try
            {
                Assert(tray != null && tray.Visible && handle!=IntPtr.Zero,"Tray and window");
                Assert(Topmost && IsVisible && feed.Enabled,"startup state");
                Console.WriteLine("Hotkey registration: "+registered);
                Assert(registered || (flash!=null && flash.Contains("占用")),"startup hotkey or conflict notice");
                for(int i=0;i<100 && (feed.Busy || feed.Current.HistoryBusy || !feed.Current.Received);i++) await Task.Delay(120);
                Assert(feed.Current.Received && feed.Current.Last!=null && feed.Current.Bars(false).Count>1,"WPF fetch");
                Console.WriteLine("WPF: {0} {1} {2} points",feed.Current.Last.Symbol,feed.Current.Last.Time,feed.Current.Bars(false).Count);
                bool handled=false;
                HandleMessage(handle,0x0312,new IntPtr(HotId),IntPtr.Zero,ref handled);
                Assert(handled && !IsVisible && !feed.Enabled && !clock.IsEnabled,"hotkey hide");
                Toggle();
                await Task.Delay(200);
                Assert(IsVisible && feed.Enabled && clock.IsEnabled,"hotkey restore");
                ToggleMini();
                await Task.Delay(250);
                Console.WriteLine("Mini {0} target {1} x {2}; actual {3} x {4}, dpi {5}",Mini,Width,Height,ActualWidth,ActualHeight,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                Assert(Mini && Math.Abs(ActualWidth-292)<1 && Math.Abs(ActualHeight-46)<1,"mini size");
                opt.MiniCount=3;
                ResizeDesk();
                Changed();
                for(int i=0;i<125 && opt.VisibleSymbols().Any(k=>!feed.Stocks[k].GotDaily || !feed.Stocks[k].GotMinutes);i++)
                    await Task.Delay(120);
                Assert(Math.Abs(ActualHeight-158)<1 && opt.VisibleSymbols().All(k=>feed.Stocks[k].GotDaily && feed.Stocks[k].GotMinutes),"3 active charts and supporting daily data");
                Page("list");
                entry.Text="茅台";
                await Task.Delay(150);
                Assert(matches.First().Code=="sh600519","native search");
                UpdateCatalog();
                for(int i=0;i<150 && updatingCatalog;i++) await Task.Delay(100);
                Assert(!updatingCatalog && catalog.Updated!=DateTime.MinValue && matches.First().Code=="sh600519","catalog background refresh retains live query");
                AddStocks();
                Assert(opt.Selected=="sh600519","native name add");
                RemoveStock("sh600519");
                entry.Text="000001";
                AddStocks();
                Assert(opt.Selected=="sz000001","native add");
                RemoveStock("sz000001");
                Page("settings");
                await Task.Delay(150);
                ClickAt(324,225);
                await Task.Delay(120);
                Assert(cue!=null && cue.IsOpen && !opt.OpeningReminder && opt.LastOpeningDate==0,"preview does not schedule or consume alerts");
                ClickAt(32,225);
                Assert(reminderClock.IsEnabled,"activate alert timer");
                ClickAt(32,225);
                Assert(!cue.IsOpen && !reminderClock.IsEnabled,"disable and dismiss");
                await CheckNativeHover();
                ClickAt(SliderLeft,65);
                EndSlide();
                ClickAt(SliderLeft,97);
                EndSlide();
                Page("home");
                await Task.Delay(150);
                Assert(opt.Alpha==0 && opt.ContentAlpha==0 && IsVisible,"clear window stays interactive");
                Conceal();
                menu.Items.Cast<System.Windows.Forms.ToolStripItem>().First(i=>i.Text=="偏好设置").PerformClick();
                await Task.Delay(250);
                Assert(page=="settings" && IsVisible && !Mini && !sliding,"tray settings restores a hidden clear window");
                ClickAt(267,22);
                Assert(opt.Alpha==92 && opt.ContentAlpha==100,"native opacity reset");
                ClickAt(SliderLeft,65);
                EndSlide();
                ClickAt(SliderLeft+SliderWidth*.60,97);
                Assert(sliding && face.IsMouseCaptured,"native slider drag captures mouse");
                EndSlide();
                Console.WriteLine("After native slide: background {0}%, content {1}%",opt.Alpha,opt.ContentAlpha);
                Assert(opt.Alpha==0 && opt.ContentAlpha==60 && !face.IsMouseCaptured,"native slider respects press position");
                opt.GreenUp=true;
                Page("home");
                TogglePin();
                Assert(!Topmost,"topmost toggled");
                Save();
                Assert(LocalStore.Load<Preferences>("settings").Alpha==0,"save state");
                Assert(LocalStore.Load<Preferences>("settings").ContentAlpha==60,"restore content opacity");
                Assert(LocalStore.Load<Preferences>("settings").MiniCount==3,"restore mini count");
                Assert(LocalStore.Load<Preferences>("settings").GreenUp,"restore colors");
                Assert(LocalStore.Load<Preferences>("settings").HoverOnly,"restore hover setting");
                Console.WriteLine("Native pass: {0} checks",checks);
            }
            catch(Exception e) { Console.WriteLine(e); Environment.ExitCode=1; }
            finally { Close(); }
        }
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                bool native=args.Contains("--native");
                bool login=args.Contains("--login");
                output=Path.GetFullPath(Path.Combine("build","views"));
                Directory.CreateDirectory(output);
                LocalStore.Folder=Path.Combine(output,login ? "login-data" : native ? "ui-data" : "render-data");
                testStartup=Path.Combine(output,"启动测试 "+Guid.NewGuid().ToString("N"));
                var app=new Application();
                var pref=new Preferences { OpeningReminder=login, LastOpeningDate=login ? OpeningSchedule.DateKey(Trading.Now) : 0 };
                bool profile=args.Length==2 && args[0]=="--profile";
                if(profile)
                {
                    ProfileTool.Merge(pref,File.ReadAllText(args[1]));
                    // Keep personal symbols out of screenshots, even for a profile containing a watchlist.
                    string[] sample={"sh000001","sz399001","sz399006","sh000300","sh000905","sh000016","sh000688","sh000852"};
                    pref.Symbols=sample.Take(Math.Max(4,pref.MiniCount)).ToArray();
                    pref.Selected=null;
                }
                if (login) pref.Symbols=new string[0];
                pref.Check();
                var view=new Desk(pref,new StartupShortcut(testStartup,System.Reflection.Assembly.GetExecutingAssembly().Location));
                if(profile)
                {
                    view.SeedMarket();
                    view.SetPointerInside(true);
                    view.Image("profile");
                }
                else if(login)
                {
                    app.Startup+=(s,a)=>view.ExerciseLogin();
                    Program.Run(app,view,true);
                }
                else if(native)
                {
                    view.IsVisibleChanged+=(s,e)=>{
                        if (view.IsVisible && !(System.Threading.SynchronizationContext.Current is DispatcherSynchronizationContext))
                            throw new InvalidOperationException("Quote window must open on the WPF dispatcher");
                    };
                    view.ContentRendered+=(s,a)=>{ if(view.checks==0) view.ExerciseNative(); };
                    Program.Run(app,view,false);
                }
                else if (args.Contains("--live")) view.OffScreen(true);
                else view.OfflinePreview();
                return Environment.ExitCode;
            }
            catch(Exception ex) { Console.WriteLine(ex); return 1; }
            finally
            {
                if (testStartup!=null && Directory.Exists(testStartup))
                {
                    File.Delete(Path.Combine(testStartup,"StockFloat.lnk"));
                    Directory.Delete(testStartup,false);
                }
            }
        }
    }
}
