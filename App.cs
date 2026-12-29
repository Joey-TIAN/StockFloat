using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace StockFloat
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool startup = args.Contains(StartupShortcut.Argument,StringComparer.OrdinalIgnoreCase);
            var instance=AppInstance.Current;
            LocalStore.Folder=instance.Folder;
            bool first;
            using (var mutex = new Mutex(true, instance.MutexName, out first))
            using (var reveal = new EventWaitHandle(false, EventResetMode.AutoReset, instance.RevealName))
            using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset,
                instance.ExitName(System.Diagnostics.Process.GetCurrentProcess().Id)))
            {
                if (!first) { if (!startup) reveal.Set(); return; }
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                ServicePointManager.DefaultConnectionLimit = 6;
                var app = new Application();
                var settings = LocalStore.Load<Preferences>("settings");
                if (instance.Named && !System.IO.File.Exists(System.IO.Path.Combine(instance.Folder,"settings.xml")))
                    settings.Hotkey=3;
                settings.Check();
                var desk = new Desk(settings);
                var wait = ThreadPool.RegisterWaitForSingleObject(reveal, (s,t) =>
                    app.Dispatcher.BeginInvoke(new Action(desk.Reveal)), null, -1, false);
                // A deployment can request a normal tray exit and wait for settings to be saved.
                var exit = ThreadPool.RegisterWaitForSingleObject(stop, (s,t) =>
                    app.Dispatcher.BeginInvoke(new Action(desk.Close)), null, -1, true);
                Run(app,desk,startup);
                exit.Unregister(null);
                wait.Unregister(null);
            }
        }
        internal static void Run(Application app, Desk desk, bool startup)
        {
            app.ShutdownMode=ShutdownMode.OnMainWindowClose;
            // Let WPF start the dispatcher before showing a window or starting async quote work.
            if (!startup) { app.Run(desk); return; }
            app.MainWindow=desk;
            app.Startup+=(s,e)=>new WindowInteropHelper(desk).EnsureHandle();
            app.Run();
        }
    }

    internal sealed class Face : FrameworkElement
    {
        public Action<DrawingContext> Paint;
        protected override void OnRender(DrawingContext dc) { Paint(dc); }
    }

    internal sealed partial class Desk : Window
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr handle, int id);
        const int HotId = 6127;
        IntPtr handle;
        bool registered, closing, dragging, sliding, slidingContent, dirty;
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip menu;
        System.Drawing.Icon icon;
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly Preferences opt;
        readonly StartupShortcut startupLink;
        StartupState startupState;
        readonly Feed feed;
        readonly Face face = new Face();
        readonly TextBox entry = new TextBox();
        readonly ToolTip tip = new ToolTip();
        string page = "home", flash, tipText;
        DateTime flashUntil, saveAt;
        int offset, manageOffset;
        Point mouse = new Point(-1,-1);
        bool pointerInside;
        bool HoverHidden { get { return opt.HoverOnly && page!="settings" && !pointerInside; } }
        bool Mini { get { return opt.Mini && page == "home"; } }
        const int Rows = 4, ManageRows = 9;
        const int MiniHeader = 29, MiniRowHeight = 42;
        internal Desk(Preferences options, StartupShortcut startup=null)
        {
            opt = options;
            startupLink = startup ?? StartupShortcut.ForCurrentUser();
            feed = new Feed(opt);
            Title = AppInstance.Current.Title;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = opt.Pin;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            var grid = new Grid();
            Content = grid;
            grid.Children.Add(face);
            face.Paint = Paint;
            entry.FontFamily = new FontFamily("Microsoft YaHei UI");
            entry.FontSize = 14;
            entry.Background = Brushes.Transparent;
            entry.BorderThickness = new Thickness(0);
            entry.Padding = new Thickness(0);
            entry.Width = 212;
            entry.Height = 30;
            entry.HorizontalAlignment = HorizontalAlignment.Left;
            entry.VerticalAlignment = VerticalAlignment.Top;
            entry.VerticalContentAlignment = VerticalAlignment.Center;
            entry.Margin = new Thickness(25,56,0,0);
            entry.MaxLength = 550;
            entry.Visibility = Visibility.Collapsed;
            entry.TextChanged += (s,e) => Lookup();
            grid.Children.Add(entry);
            TextOptions.SetTextFormattingMode(face, TextFormattingMode.Display);
            tip.PlacementTarget = face;
            ToolTipService.SetInitialShowDelay(face, 500);
            ToolTipService.SetShowDuration(face, 7000);
            // Track the whole window so crossing into the search field never hides the list.
            MouseEnter += (s,e) => SetPointerInside(true);
            MouseLeave += (s,e) => SetPointerInside(false);
            PreviewMouseMove += (s,e) => {
                if (opt.HoverOnly && IsMouseCaptureWithin) SetPointerInside(InBounds(e.GetPosition(this)));
            };
            face.MouseMove += MovePointer;
            face.MouseLeave += (s,e) => { if (!sliding) ClearHover(); };
            face.MouseLeftButtonDown += Press;
            face.MouseLeftButtonUp += (s,e) => EndSlide();
            face.LostMouseCapture += (s,e) => sliding = false;
            face.MouseRightButtonUp += (s,e) => { if (menu != null) menu.Show(Forms.Cursor.Position); };
            MouseWheel += Wheel;
            PreviewKeyDown += Keys;
            SourceInitialized += InitNative;
            Activated += (s,e) => { if (page=="settings") ReadStartup(); };
            Loaded += (s,e) => { Fit(); EnsureVisible(); feed.Tick(); };
            LocationChanged += (s,e) => { if (IsLoaded && !closing) Changed(); };
            IsVisibleChanged += (s,e) => {
                feed.Enabled = IsVisible && !closing;
                SetPointerInside(IsVisible && IsMouseOver);
                if (feed.Enabled) { clock.Start(); feed.Refresh(true); }
                else { clock.Stop(); ClearHover(); Save(); }
            };
            feed.Changed = () => { if (!closing && IsVisible) Redraw(); };
            clock.Tick += (s,e) => {
                feed.Tick();
                if (dirty && DateTime.UtcNow >= saveAt) Save();
                if (flash != null && DateTime.UtcNow > flashUntil) { flash = null; Redraw(); }
                if (DateTime.UtcNow.Millisecond < 250) Redraw();
            };
            ResizeDesk();
            var area = SystemParameters.WorkArea;
            Left = double.IsNaN(opt.Left) || double.IsInfinity(opt.Left) ? area.Right - Width - 24 : opt.Left;
            Top = double.IsNaN(opt.Top) || double.IsInfinity(opt.Top) ? area.Top + 60 : opt.Top;
        }
        void InitNative(object sender, EventArgs e)
        {
            handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(HandleMessage);
            ConfigureKey();
            icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示 / 隐藏", null, (s,a) => Toggle());
            menu.Items.Add("切换迷你模式", null, (s,a) => { Reveal(); ToggleMini(); });
            menu.Items.Add("管理自选", null, (s,a) => { Reveal(); Page("list"); });
            menu.Items.Add("偏好设置", null, (s,a) => { Reveal(); Page("settings"); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出浮光", null, (s,a) => Close());
            tray = new Forms.NotifyIcon { Icon = icon, ContextMenuStrip = menu, Text = Title+" · 单击显示或隐藏", Visible = true };
            tray.MouseClick += (s,a) => { if (a.Button == Forms.MouseButtons.Left) Toggle(); };
            StartReminder();
        }
        void ReadStartup()
        {
            startupState=startupLink.Read();
            Redraw();
        }
        void ToggleStartup()
        {
            bool enable=startupState!=StartupState.On;
            try { startupState=startupLink.Set(enable); }
            catch (Exception) { ReadStartup(); }
            if (startupState==StartupState.Conflict) Notify("存在同名快捷方式，未修改",4);
            else if (startupState!=(enable ? StartupState.On : StartupState.Off))
                Notify("自启设置未生效，请检查启动文件夹权限",4);
            Redraw();
        }
        EventWaitHandle hotkeyBusy;
        void ConfigureKey()
        {
            if (hotkeyBusy!=null) { hotkeyBusy.Dispose(); hotkeyBusy=null; }
            if (registered) UnregisterHotKey(handle,HotId);
            registered = opt.Hotkey != 3 && RegisterHotKey(handle, HotId,
                0x4000u | (opt.Hotkey == 0 ? 3u : opt.Hotkey == 1 ? 1u : 0u), opt.Hotkey == 2 ? 0x77u : 0x51u);
            if (opt.Hotkey != 3 && !registered)
            {
                hotkeyBusy=new EventWaitHandle(true,EventResetMode.ManualReset,
                    @"Local\StockFloat.HotkeyBusy."+System.Diagnostics.Process.GetCurrentProcess().Id);
                Notify("快捷键被占用，可在设置中更换", 5);
            }
        }
        IntPtr HandleMessage(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0312 && w.ToInt32() == HotId) { handled = true; Toggle(); }
            return IntPtr.Zero;
        }
        internal void Reveal()
        {
            if (closing) return;
            if (!IsVisible) Show();
            Fit();
            Activate();
            if (page == "list") entry.Focus();
        }
        void Conceal()
        {
            if (menu != null) menu.Close();
            EndSlide();
            ClearHover();
            Hide();
        }
        void Toggle() { if (IsVisible) Conceal(); else Reveal(); }
        protected override void OnClosed(EventArgs e)
        {
            closing = true;
            clock.Stop();
            reminderClock.Stop();
            HideCue();
            feed.Enabled = false;
            if (registered) UnregisterHotKey(handle,HotId);
            if (hotkeyBusy!=null) hotkeyBusy.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); menu.Dispose(); }
            if (icon != null) icon.Dispose();
            Save();
            foreach (var t in feed.Stocks.Values) t.Persist(true);
            base.OnClosed(e);
        }
        void Redraw() { face.InvalidateVisual(); }
        void Changed()
        {
            dirty = true;
            saveAt = DateTime.UtcNow.AddMilliseconds(400);
            Redraw();
        }
        void Save()
        {
            if (!dirty) return;
            dirty = false;
            if (IsLoaded) { opt.Left = Left; opt.Top = Top; }
            if (!LocalStore.Save("settings",opt)) Notify("设置未写入，请检查本地目录权限",5);
        }
        void Notify(string message, int seconds = 3)
        {
            flash = message;
            flashUntil = DateTime.UtcNow.AddSeconds(seconds);
            Redraw();
        }
        void Fit()
        {
            if (handle == IntPtr.Zero) return;
            var source = PresentationSource.FromVisual(this);
            if (source == null) return;
            var area = Forms.Screen.FromHandle(handle).WorkingArea;
            var transform = source.CompositionTarget.TransformFromDevice;
            Point a = transform.Transform(new Point(area.Left,area.Top)), b = transform.Transform(new Point(area.Right,area.Bottom));
            Left = Math.Max(a.X,Math.Min(Left,b.X-Width));
            Top = Math.Max(a.Y,Math.Min(Top,b.Y-Height));
        }
        void ResizeDesk()
        {
            Width = Mini ? 292 : 372;
            Height = !Mini ? 526 : opt.MiniRows <= 1 ? 46 : MiniHeader+MiniRowHeight*opt.MiniRows+3;
            if (IsLoaded) Fit();
        }
        bool InBounds(Point p)
        {
            return p.X>=0 && p.Y>=0 && p.X<Width && p.Y<Height;
        }
        void SetPointerInside(bool inside)
        {
            bool previous = HoverHidden;
            pointerInside = inside;
            if (HoverHidden==previous) return;
            if (HoverHidden)
            {
                hits.Clear();
                ClearHover();
            }
            else Redraw();
            if (page=="list") SyncSearchField();
        }
        void SyncSearchField()
        {
            bool show = page=="list" && !HoverHidden;
            entry.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show && IsActive) entry.Focus();
        }
        void Page(string next)
        {
            EndSlide();
            if(page=="list" && next!="list") entry.Clear();
            page = next;
            if (next=="settings") ReadStartup();
            flash = null;
            ClearHover();
            ResizeDesk();
            // Completing settings can shrink the window out from under the pointer.
            if (IsLoaded) pointerInside = IsMouseOver && InBounds(Mouse.GetPosition(this));
            SyncSearchField();
            if (next == "list")
            {
                if (IsLoaded && !catalogAttempted && catalog.Updated==DateTime.MinValue) UpdateCatalog();
                entry.Foreground = Ink;
                entry.CaretBrush = Accent;
            }
            else { Keyboard.ClearFocus(); Focus(); }
            EnsureVisible();
            feed.Tick();
            Redraw();
        }
        void ToggleMini() { opt.Mini = !opt.Mini; Page("home"); Changed(); }
        void TogglePin() { opt.Pin = !opt.Pin; Topmost = opt.Pin; Changed(); }
        void TogglePeriod(bool daily) { opt.Daily = daily; Changed(); feed.Tick(); }
        void SelectStock(string code)
        {
            if (code == null || !feed.Stocks.ContainsKey(code)) return;
            opt.Selected = code;
            EnsureVisible();
            Changed();
            feed.Tick();
        }
        void EnsureVisible()
        {
            int index = Array.IndexOf(opt.Symbols,opt.Selected);
            if (index < offset) offset = index;
            else if (index >= offset+Rows) offset = index-Rows+1;
            offset = Math.Max(0,Math.Min(offset,opt.Symbols.Length-Rows));
            manageOffset = Math.Max(0,Math.Min(manageOffset,opt.Symbols.Length-ManageRows));
        }
        void Step(int delta)
        {
            int count = opt.Symbols.Length;
            if (count == 0) return;
            SelectStock(opt.Symbols[(Array.IndexOf(opt.Symbols,opt.Selected) + delta + count) % count]);
        }
        void AddCodes(string[] codes,bool clear)
        {
            if (codes.Length == 0 || codes.Any(string.IsNullOrEmpty)) return;
            var next = opt.Symbols.Concat(codes).Distinct().ToArray();
            if (next.Length > Preferences.Capacity) { Notify("自选最多可放 40 只"); return; }
            string added = codes.FirstOrDefault(x => !feed.Stocks.ContainsKey(x));
            foreach (var c in next) if (!feed.Stocks.ContainsKey(c)) feed.Stocks[c] = new Ticker(c);
            int delta = next.Length - opt.Symbols.Length;
            opt.Symbols = next;
            if(clear) entry.Clear();
            SelectStock(added ?? codes[0]);
            manageOffset = Math.Max(0,Math.Min(Array.IndexOf(next,opt.Selected),next.Length-ManageRows));
            feed.Refresh(false);
            if (delta==0) Notify("已在自选中，已选中");
            else if (clear || delta>1) Notify(delta==1 ? "已添加 "+NameOf(feed.Current) : "已添加 " + delta + " 只");
            if(page=="list") entry.Focus();
        }
        void RemoveStock(string code)
        {
            int i = Array.IndexOf(opt.Symbols,code);
            if (i < 0) return;
            opt.Symbols = opt.Symbols.Where(x => x != code).ToArray();
            feed.Stocks.Remove(code);
            evaluations.Remove(code);
            LocalStore.Forget(code);
            if (opt.Selected == code) opt.Selected = opt.Symbols.Length == 0 ? null : opt.Symbols[Math.Min(i,opt.Symbols.Length-1)];
            EnsureVisible();
            Changed();
            feed.Tick();
        }
        void Reorder(int from, int step)
        {
            int to = from+step;
            if (to < 0 || to >= opt.Symbols.Length) return;
            var symbols = (string[])opt.Symbols.Clone();
            symbols[from] = opt.Symbols[to];
            symbols[to] = opt.Symbols[from];
            opt.Symbols = symbols;
            manageOffset = Math.Max(0,Math.Min(manageOffset,to));
            if (to >= manageOffset+ManageRows) manageOffset = to-ManageRows+1;
            EnsureVisible();
            Changed();
        }
        void Keys(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            if (e.Key == Key.Escape) Conceal();
            else if (e.Key == Key.F5) { feed.Refresh(true); Notify("正在更新报价与图表",1); }
            else if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control) ToggleMini();
            else if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control) Page(page == "list" ? "home" : "list");
            else if (e.Key == Key.Enter && page == "list") AddStocks();
            else if (page=="list" && Searching && (e.Key==Key.Up || e.Key==Key.Down)) MoveMatch(e.Key==Key.Up ? -1 : 1);
            else if (page=="list" && Searching && (e.Key==Key.PageUp || e.Key==Key.PageDown))
                MoveMatch(e.Key==Key.PageUp ? -ManageRows : ManageRows);
            else if (page != "home") e.Handled = false;
            else if (e.Key == Key.Up || e.Key == Key.Left) Step(-1);
            else if (e.Key == Key.Down || e.Key == Key.Right) Step(1);
            else if (e.Key == Key.Space) TogglePeriod(!opt.Daily);
            else if (e.Key >= Key.D1 && e.Key <= Key.D5) { opt.Mode = Preferences.Modes[e.Key - Key.D1]; Changed(); }
            else e.Handled = false;
        }
        bool AdjustOpacity(ModifierKeys modifiers, int step)
        {
            bool content = modifiers == (ModifierKeys.Control | ModifierKeys.Shift);
            if (!content && modifiers != ModifierKeys.Control) return false;
            int value = SetAlpha(content,(content ? opt.ContentAlpha : opt.Alpha) - step * 5);
            if (!Mini && page!="settings") Notify((content ? "内容" : "背景")+"不透明度  "+value+"%",1);
            return true;
        }
        void Wheel(object sender, MouseWheelEventArgs e)
        {
            int step = e.Delta > 0 ? -1 : 1;
            if (AdjustOpacity(Keyboard.Modifiers,step)) e.Handled = true;
            else if (page == "list")
            {
                if(Searching)
                {
                    matchOffset=Math.Max(0, Math.Min(matchOffset+step,matches.Count-ManageRows));
                    matchIndex=Math.Max(matchOffset,Math.Min(matchIndex,matchOffset+ManageRows-1));
                    Redraw();
                    return;
                }
                manageOffset = Math.Max(0,Math.Min(manageOffset+step,opt.Symbols.Length-ManageRows));
                Redraw();
            }
            else if (!Mini && page == "home" && e.GetPosition(face).Y >= 381 && opt.Symbols.Length>Rows)
            {
                offset = Math.Max(0, Math.Min(offset+step,opt.Symbols.Length-Rows));
                Redraw();
            }
            else if (page == "home") Step(step);
        }

        sealed class Hit
        {
            public Rect Box;
            public Action Run;
            public string Help;
            public Cursor Cursor;
        }
        readonly List<Hit> hits = new List<Hit>();
        Hit FindHit(Point p) { return hits.LastOrDefault(x => x.Box.Contains(p)); }
        void ClearHover()
        {
            mouse = new Point(-1,-1);
            tipText = null;
            tip.IsOpen = false;
            face.ToolTip = null;
            face.Cursor = Cursors.Arrow;
            Redraw();
        }
        void Press(object s, MouseButtonEventArgs e)
        {
            if (HoverHidden) return;
            mouse = e.GetPosition(face);
            var hit = FindHit(mouse);
            tip.IsOpen = false;
            if (hit != null && hit.Run != null) { hit.Run(); return; }
            if (e.ClickCount == 2 && page == "home")
            {
                if (Mini && opt.MiniRows>1 && mouse.Y>=MiniHeader)
                {
                    int row=(int)((mouse.Y-MiniHeader)/MiniRowHeight);
                    if (row<opt.MiniRows) SelectStock(opt.VisibleSymbols()[row]);
                }
                ToggleMini(); return;
            }
            if (e.LeftButton != MouseButtonState.Pressed) return;
            dragging = true;
            try { DragMove(); } catch (InvalidOperationException) { }
            finally { dragging = false; Fit(); ClearHover(); }
        }
        void MovePointer(object s, MouseEventArgs e)
        {
            if (dragging || HoverHidden) return;
            mouse = e.GetPosition(face);
            if (sliding) { Slide(); return; }
            var hit = FindHit(mouse);
            face.Cursor = hit == null ? Cursors.Arrow : hit.Cursor;
            string help = hit == null || (page=="home" && opt.ContentAlpha==0) ? null : hit.Help;
            if (tipText != help)
            {
                tip.IsOpen = false;
                tipText = help;
                tip.Opacity = page=="home" ? opt.ContentAlpha*.01 : 1;
                tip.Content = help;
                face.ToolTip = help == null ? null : tip;
            }
            Redraw();
        }
        const double SliderLeft = 113, SliderWidth = 190;
        int SetAlpha(bool content, int value)
        {
            value = Math.Max(0,Math.Min(100,value));
            if (content)
            {
                opt.ContentAlpha = value;
                if (page=="home")
                {
                    tip.Opacity = value*.01;
                    if (value==0) tip.IsOpen=false;
                }
            }
            else opt.Alpha = value;
            Changed();
            return value;
        }
        void StartSlide(bool content)
        {
            slidingContent = content;
            // CaptureMouse can synchronously dispatch a pointer move. Apply the original press first.
            Slide();
            sliding = face.CaptureMouse();
        }
        void EndSlide() { if (sliding) { sliding = false; face.ReleaseMouseCapture(); } }
        void Slide() { SetAlpha(slidingContent,(int)Math.Round(100*(mouse.X-SliderLeft)/SliderWidth)); }
    }
}
