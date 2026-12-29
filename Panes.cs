using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StockFloat
{
    internal sealed partial class Desk
    {
        string HideHint { get { return "隐藏  ·  Esc" + (registered ? "  /  " + Preferences.Keys[opt.Hotkey] : "") + "\n单击托盘图标恢复"; } }
        void PageHeader(string label)
        {
            IconButton("back",24,23,()=>Page("home"),"返回行情");
            Txt(label,48,23,16,Ink,true);
            IconButton("hide",346,22,Conceal,HideHint);
            Line(16,43,356,43,Tint(.09));
        }
        void OpacitySlider(double y, bool content)
        {
            int value = content ? opt.ContentAlpha : opt.Alpha;
            string hint = content ? "主窗和迷你窗的文字、图表、图标和结论\nCtrl + Shift + 滚轮"
                                  : "背景不透明度 ≤ 45% 时自动加深文字\nCtrl + 滚轮";
            Txt(content ? "内容不透明度" : "背景不透明度",19,y,13,Ink,true);
            Txt(value+"%",353,y,13,Accent,true,-1);
            bool hover = Zone(SliderLeft-9,y-14,SliderWidth+18,28,()=>StartSlide(content),hint,Cursors.SizeWE);
            double x=SliderLeft+SliderWidth*value/100.0;
            Box(SliderLeft,y-2,SliderWidth,4,2,Tint(.16));
            Box(SliderLeft,y-2,x-SliderLeft,4,2,Accent);
            if (hover || (sliding && slidingContent==content)) Dot(x,y,10,Fade(Accent,.16));
            Dot(x,y,6.5,Accent);
            Dot(x,y,2.8,Base);
        }
        static readonly SolidColorBrush SampleDesktop = Hex(0x88969f);
        void OpacityPreview()
        {
            var colors = opt.Alpha<=45 ? Clear : Palette;
            var gain = colors[opt.GreenUp ? 5 : 4];
            Txt("效果预览",19,128,12,Muted);
            Box(105,115,249,26,6,SampleDesktop);
            Box(105,115,249,26,6,Fade(colors[0],opt.Alpha*.01));
            canvas.PushOpacity(opt.ContentAlpha*.01);
            Txt("示例股份",116,128,12,colors[1],true);
            PathLine(gain,1.5,177,132,186,127,193,130,202,124,208,126,220,121);
            Txt("28.36",277,128,13,colors[1],true,-1);
            Txt("+1.25%",343,128,12,gain,true,-1);
            canvas.Pop();
        }
        void CheckOption(double y, string label, bool selected, Action toggle, string detail, string help,
            bool preview=false, double left=17, double width=338)
        {
            bool hover=Zone(left,y-15,preview ? 275 : width,30,toggle,help);
            if (hover || selected)
                Box(left,y-15,width,30,6,selected ? Fade(Accent,hover ? .14 : .085) : Tint(.055));
            var mark = new Rect(left+7.5,y-7.5,15,15);
            canvas.DrawRoundedRectangle(selected ? Accent : null,Stroke(selected || hover ? Accent : Muted,1.2),mark,3,3);
            if (selected) PathLine(Base,1.8,left+11,y,left+14,y+3,left+19,y-3);
            Txt(label,left+31,y,13,selected ? Accent : Ink,true);
            Txt(detail,preview ? 283 : 346,y,11.5,Muted,false,-1);
            if (preview)
            {
                bool over=Zone(294,y-14,61,28,ShowCue,"预览 4 秒，不改变提醒设置");
                Box(299,y-11,50,22,5,Fade(Accent,over ? .23 : .11));
                Txt("预览",324,y,12,Accent,true,1);
            }
        }
        void SettingsPane()
        {
            PageHeader("偏好设置");
            bool reset = Zone(218,7,102,32,()=>{
                opt.Alpha=Preferences.DefaultAlpha;
                opt.ContentAlpha=Preferences.DefaultContentAlpha;
                Changed();
            },"仅还原背景和内容的不透明度");
            Txt("还原不透明度",311,23,12,reset ? Ink : Accent,true,-1);
            OpacitySlider(65,false);
            OpacitySlider(97,true);
            OpacityPreview();
            CheckOption(161,"仅鼠标悬停时显示",opt.HoverOnly,()=>{opt.HoverOnly=!opt.HoverOnly; Changed();},
                "移出隐藏，行情继续更新","移回原位置即可查看行情、自选和分析依据\n偏好设置始终可见");
            string startupHint = startupState==StartupState.PreviousVersion ? "已关联旧版，勾选改用此版"
                : startupState==StartupState.Conflict ? "启动文件夹有同名文件"
                : startupState==StartupState.Unavailable ? "无法读取启动快捷方式" : "登录后隐藏到托盘";
            CheckOption(193,"开机自启",startupState==StartupState.On,ToggleStartup,startupHint,
                "仅对当前 Windows 用户生效\n手动双击程序仍可显示窗口");
            CheckOption(225,"开盘提醒",opt.OpeningReminder,ToggleReminder,"09:30 · 静音无文字",
                "北京时间早盘开盘时，在屏幕右下角显示 4 秒\n隐藏到托盘时也会提醒，不展开行情",true);
            Line(18,246,354,246,Tint(.09));
            Txt("外观",19,265,13,Ink,true);
            Choice("深色",56,252,50,!opt.Light,()=>{opt.Light=false; Changed();});
            Choice("浅色",109,252,50,opt.Light,()=>{opt.Light=true; Changed();});
            Line(174,257,174,273,Tint(.12));
            Txt("始终置顶",189,265,13,Ink,true);
            Choice("开启",252,252,49,opt.Pin,()=>{if (!opt.Pin) TogglePin();});
            Choice("关闭",304,252,50,!opt.Pin,()=>{if (opt.Pin) TogglePin();});
            Txt("盘中刷新",19,297,13,Ink,true);
            for (int i=1;i<=3;i++)
            {
                int n=i;
                Choice(n+" 秒",111+82*(i-1),284,79,opt.Interval==n,()=>{opt.Interval=n; Changed(); feed.Refresh(false);});
            }
            bool taken=handle!=IntPtr.Zero && opt.Hotkey!=3 && !registered;
            Txt(taken ? "快捷键被占用" : "全局隐藏 / 恢复",19,329,12.5,taken ? Gold : Ink,true);
            double[] edges={111,205,265,304,356};
            for(int i=0;i<4;i++)
            {
                int n=i;
                Choice(Preferences.Keys[i],edges[i],316,edges[i+1]-edges[i]-2,opt.Hotkey==i,()=>{
                    opt.Hotkey=n; ConfigureKey(); Changed();
                });
            }
            Line(18,348,354,348,Tint(.09));
            Txt("迷你窗只数",19,371,13.5,Ink,true);
            for (int i=1;i<=Preferences.MaxMini;i++)
            {
                int n=i;
                Choice(n.ToString(),104+31.5*(i-1),358,30,opt.MiniCount==n,()=>{opt.MiniCount=n; Changed();},
                    "迷你窗最多显示 "+n+" 只，随自选顺序排列");
            }
            CheckOption(401,"迷你窗仅编号",opt.Numbered,()=>{opt.Numbered=!opt.Numbered; Changed();},null,
                "迷你窗用自选序号替代名称，隐藏价格与持仓提示\n双击仍可展开完整行情",false,17,160);
            CheckOption(401,"显示持仓参考",opt.ShowSignals,()=>{opt.ShowSignals=!opt.ShowSignals; Changed();},null,
                "显示未经收益回测的技术规则，未读取账户\n编号模式始终隐藏持仓提示",false,184,171);
            Txt("涨跌配色",19,433,13.5,Ink,true);
            ColorChoice(106,false);
            ColorChoice(234,true);
            Button("退出程序",17,467,113,38,Close);
            Button("完成",140,467,215,38,()=>Page("home"),true);
        }
        void ColorChoice(int x, bool greenUp)
        {
            bool active=opt.GreenUp==greenUp;
            bool over=Zone(x,416,120,34,()=>{ opt.GreenUp=greenUp; Changed(); },
                "同步切换涨跌幅、K 线、MACD 柱及买卖结论颜色");
            Box(x,416,120,34,8,active ? Fade(Accent,.13) : Tint(over ? .095 : .04));
            if(active)
                canvas.DrawRoundedRectangle(null,Stroke(Fade(Accent,.62),1),new Rect(x+.5,416.5,119,33),8,8);
            Txt(greenUp ? "绿涨 ↑" : "红涨 ↑",x+31,433,12.5,Palette[greenUp ? 5 : 4],true,1);
            Line(x+60,427,x+60,439,Tint(.16));
            Txt(greenUp ? "红跌 ↓" : "绿跌 ↓",x+89,433,12.5,Palette[greenUp ? 4 : 5],true,1);
        }
        void ListPane()
        {
            PageHeader("管理自选");
            Txt(opt.Symbols.Length+" / "+Preferences.Capacity,130,24,12,Muted);
            bool hover=Zone(215,7,102,32,UpdateCatalog,CatalogLabel+
                "  ·  "+catalog.Items.Count+" 条\n从巨潮资讯、上交所重新获取目录");
            Txt(updatingCatalog ? "更新中…" : "更新目录",308,23,12,hover ? Ink : Accent,true,-1);
            Box(16,53,257,36,7,Tint(.075));
            if (entry.Text.Length==0) Txt("名称、拼音首字母或代码",28,71,13,Muted);
            else IconButton("remove",255,71,()=>{entry.Clear();entry.Focus();},"清空搜索，返回自选列表");
            Button(Batch ? "批量添加" : "添加",280,53,76,36,AddStocks,true);
            if (Searching)
            {
                SearchRows();
                Button("完成",16,469,340,38,()=>Page("home"),true);
                return;
            }
            Txt("支持模糊搜索，也可用逗号或空格批量粘贴代码",18,106,11.5,Muted);
            int total=opt.Symbols.Length;
            if (total==0) Txt("搜索名称或代码，添加第一只自选",186,274,14,Muted,false,1);
            for (int i=0;i<ManageRows && i+manageOffset<total;i++)
            {
                int n=i+manageOffset;
                string code=opt.Symbols[n];
                var t=feed.Stocks[code];
                int y=142+i*37;
                bool current=opt.Selected==code;
                if (current || new Rect(12,y-17,347,34).Contains(mouse)) Box(12,y-17,347,34,7,current ? Fade(Accent,.10) : Tint(.05));
                Zone(13,y-16,239,32,()=>{SelectStock(code); Page("home");},"查看 "+CodeText(code));
                Txt((n+1).ToString("00"),21,y,11,Muted);
                Txt(NameOf(t),48,y,13.5,current ? Accent : Ink,true,0,109);
                Txt(t.Error==null ? CodeText(code) : "报价异常",164,y,12,t.Error==null ? Muted : Gold);
                IconButton("up",259,y,()=>Reorder(n,-1),"上移",false,n<1);
                IconButton("down",294,y,()=>Reorder(n,1),"下移",false,n+1==total);
                IconButton("remove",337,y,()=>RemoveStock(code),"移除 "+NameOf(t));
            }
            ScrollBar(125,ManageRows*37,total,ManageRows,manageOffset);
            Button("完成",16,469,340,38,()=>Page("home"),true);
        }
        void ScrollBar(int y,int h,int count,int pageSize,int start)
        {
            if(count<=pageSize) return;
            double span=h*(double)pageSize/count;
            Box(364,y,2,h,1,Tint(.07));
            Box(364,y+(h-span)*start/(count-pageSize),2,span,1,Fade(Muted,.62));
        }
        string State(Ticker t)
        {
            if(t==null) return "暂无自选";
            if(t.Error!=null) return t.Last==null ? "获取失败" : "缓存";
            if(!t.Received) return t.Last==null ? "获取中" : "缓存";
            return Trading.Status(t.Last,Trading.Now);
        }
        bool Warn(Ticker t)
        {
            return t!=null && (t.Error!=null || !t.Received || Trading.Stale(t.Last,Trading.Now) || !Trading.Traded(t.Last));
        }
        string QuoteHint(Ticker t)
        {
            if (t==null) return null;
            return (t.Last==null ? CodeText(t.Code) : NameOf(t)+"   "+t.Last.Time.ToString("yyyy-MM-dd HH:mm:ss")+" 北京时间")
                + "\n" + (t.Error ?? State(t)+"  ·  行情源报价时间，可能有延迟");
        }
        void MiniPane()
        {
            var t=feed.Current;
            if (opt.MiniRows>1)
            {
                var symbols=opt.VisibleSymbols();
                Txt(opt.Numbered ? "自选" : (opt.Daily ? "日 K" : "分时")+" · "+opt.Mode,12,14,11.5,Accent,true);
                var q=t.Last;
                string time=q==null ? "" : q.Time.ToString(Trading.Active(Trading.Now) && !Warn(t) ? "HH:mm:ss" : "MM/dd");
                Txt(State(t)+"  "+time,94,14,11.5,Warn(t) ? Gold : Muted,false,0,105);
                IconButton("settings",213,14,()=>Page("settings"),"调整迷你窗只数与透明度");
                IconButton("expand",243,14,ToggleMini,"展开行情   Ctrl + M");
                IconButton("hide",274,13,Conceal,HideHint);
                for(int i=0;i<symbols.Length;i++)
                {
                    int top=MiniHeader+MiniRowHeight*i;
                    Line(12,top,280,top,Tint(.095));
                    MiniRow(feed.Stocks[symbols[i]],top,true);
                }
                return;
            }
            if (t==null)
            {
                Button("＋ 添加自选",9,7,212,32,()=>Page("list"));
            }
            else MiniRow(t,2,false);
            IconButton("expand",243,23,ToggleMini,"展开行情   Ctrl + M");
            IconButton("hide",274,22,Conceal,HideHint);
        }
        string cachedColor;
        SolidColorBrush lineBrush;
        SolidColorBrush MiniLineColor(SolidColorBrush automatic)
        {
            if(opt.LineColor=="auto") return automatic;
            if(cachedColor!=opt.LineColor)
            {
                lineBrush=Hex(Convert.ToInt32(opt.LineColor.Substring(1),16));
                cachedColor=opt.LineColor;
            }
            return lineBrush;
        }
        void MiniRow(Ticker t, int top, bool multi)
        {
            var q=t.Last;
            var bars=t.Bars(opt.Daily);
            bool numbered=opt.Numbered, warn=Warn(t);
            string id=(Array.IndexOf(opt.Symbols,t.Code)+1).ToString("00");
            var advice=opt.ShowSignals && !numbered ? Assess(t,bars,opt.Mode) : null;
            string hint=numbered ? id+"  ·  "+State(t)+(q==null ? "" : "  "+q.Time.ToString("MM/dd HH:mm:ss"))
                : (q==null && !opt.ShowCode ? State(t) : QuoteHint(t));
            if (advice!=null) hint+="\n"+PeriodLabel(t)+"  ·  "+opt.Mode+"  ·  "+advice.Title+"\n"+advice.Reason+"\n"+advice.Detail;
            hint+="\n滚轮切换自选，双击展开";
            bool over=Zone(1,top,multi ? 289 : 223,MiniRowHeight,null,hint,Cursors.SizeAll);
            if (over && multi) Box(5,top+1,282,MiniRowHeight-2,6,Tint(.05));
            bool showPrice=!numbered && opt.ShowPrice;
            bool figures=showPrice || opt.ShowPercent;
            bool simple=numbered && !figures;
            int right=multi ? 277 : 222;
            int x0=simple ? 48 : numbered ? (multi ? 62 : 51) : (multi ? 114 : 99);
            int span=right-x0-(figures ? (multi ? 82 : 72) : 0);
            int labelY=top+(numbered || (!warn && advice==null && !opt.ShowCode) ? 21 : 12);
            if(!simple) Dot(12,labelY,2.5,warn ? Gold : t==feed.Current ? Accent : Muted);
            if(numbered) Txt(id,simple ? 14 : 21,labelY,13.5,warn ? Gold : Ink,true,0,29);
            else
            {
                string name=NameOf(t);
                if(!opt.ShowCode && q==null && !catalog.Items.ContainsKey(t.Code)) name="自选 "+id;
                Txt(name,21,labelY,13.5,Ink,true,0,x0-25);
                if(warn) Txt(State(t),21,top+30,11.5,Gold,true,0,x0-23);
                else if(advice!=null) MiniSignal(advice,top,x0-23);
                else if(opt.ShowCode) Txt(CodeText(t.Code),21,top+30,11,Muted,false,0,x0-23);
            }
            bool full=multi || numbered;
            if (opt.ShowLine && bars.Count>1)
            {
                var color=MiniLineColor(numbered ? (warn ? Gold : Accent) : Gain(q));
                int n=bars.Count, start=opt.Daily ? Math.Max(0,n-55) : 0;
                double lo=bars.Skip(start).Min(p=>p.Close), hi=bars.Skip(start).Max(p=>p.Close);
                Func<int,double> x=i=>x0+(double)span*(i-start)/(n-1-start);
                Func<double,double> y=v=>top+(full ? 32 : 20)-(full ? 22 : 14)*(hi==lo ? .5 : (v-lo)/(hi-lo));
                Plot(start,n,x,y,i=>bars[i].Close,color,simple ? 1.65 : 1.4);
                if(!simple) Dot(x(n-1),y(bars[n-1].Close),2,color);
            }
            else if (opt.ShowLine && !simple) Txt(t.HistoryBusy ? "加载中" : "暂无走势",x0+span/2.0,top+(full ? 21 : 13),10.5,Muted,false,1);
            if(numbered)
            {
                if(opt.ShowPercent) Txt(warn ? State(t) : Percent(q),right,top+21,warn ? 11.5 : 14,warn ? Gold : Ink,true,-1,74);
                return;
            }
            if(!multi && q!=null)
                Txt(q.Time.ToString(Trading.Active(Trading.Now) && !Warn(t) ? "HH:mm:ss" : "MM/dd"),x0+span/2.0,top+30,10.5,Muted,false,1);
            if(showPrice) Txt(Price(q),right,top+(opt.ShowPercent ? 12 : 21),15,Ink,true,-1,70);
            if(opt.ShowPercent) Txt(Percent(q),right,top+(showPrice ? 30 : 21),12.5,Gain(q),true,-1,70);
        }
        void MiniSignal(Guidance advice, int top, int width)
        {
            var tint=AdviceColor(advice);
            if(advice.Strong)
            {
                Box(7,top+20,79,20,5,Fade(tint,.16));
                SignalMark(14,top+30,advice.Tone,tint);
            }
            Txt(advice.ShortTitle,21,top+30,advice.Strong ? 14 : 11.5,tint,true,0,width,advice.Strong);
        }
        void Dashboard()
        {
            var t=feed.Current;
            var q=t==null ? null : t.Last;
            PathLine(Accent,2.2,17,25,22,18,26,23,32,14);
            Dot(32,14,2.2,Accent);
            Txt("浮光",41,20,14,Ink,true);
            var state=State(t);
            Dot(89,21,2.75,Warn(t) ? Gold : state=="盘中" ? Accent : Muted);
            Txt(state + (q==null ? "" : "  "+q.Time.ToString("MM/dd HH:mm:ss")),98,20,11.5,Warn(t) ? Gold : Muted,false,0,140);
            if(t!=null) Zone(80,6,154,29,()=>{feed.Refresh(true); Notify("正在更新报价与图表",1);},QuoteHint(t)+"\n单击刷新  ·  F5");
            IconButton("pin",250,21,TogglePin,opt.Pin ? "取消置顶" : "置顶",opt.Pin);
            IconButton("settings",282,21,()=>Page("settings"),"设置透明度、刷新频率和快捷键");
            IconButton("mini",314,21,ToggleMini,"迷你模式   Ctrl + M");
            IconButton("hide",346,20,Conceal,HideHint);
            Line(16,40,356,40,Tint(.09));
            if(t==null)
            {
                Txt("自选列表为空",186,210,19,Ink,true,1);
                Txt("添加股票、ETF 或指数后查看行情",186,244,13,Muted,false,1);
                Button("＋ 添加自选",94,276,184,39,()=>Page("list"),true);
                return;
            }
            double nameWidth=Txt(NameOf(t),16,63,17.5,Ink,true,0,136);
            Txt(CodeText(t.Code),27+nameWidth,65,11.5,Muted);
            Choice("分时",252,51,50,!opt.Daily,()=>TogglePeriod(false),"每分钟价格样本");
            Choice("日 K",305,51,50,opt.Daily,()=>TogglePeriod(true),"近 55 根日 K，优先使用前复权");
            double w=Txt(Price(q),15,98,29,ClearMode ? Ink : Gain(q),true,0,123);
            string diff="—";
            if(Trading.Traded(q) && q.Previous>0)
            {
                double delta=q.Price-q.Previous;
                diff=(delta>0 ? "+" : "")+delta.ToString(Fmt(t.Code),System.Globalization.CultureInfo.InvariantCulture);
            }
            Txt(Percent(q),26+w,92,14,Gain(q),true);
            Txt(diff,26+w,109,11.5,Gain(q));
            Txt("高",232,92,11,Muted);
            Txt("低",232,109,11,Muted);
            Txt(q==null ? "—" : Px(t.Code,q.High),291,92,11.5,Ink,false,-1,45);
            Txt(q==null ? "—" : Px(t.Code,q.Low),291,109,11.5,Ink,false,-1,45);
            Txt("昨收",355,92,11,Muted,false,-1);
            Txt(q==null ? "—" : Px(t.Code,q.Previous),355,109,11.5,Ink,false,-1,58);
            var bars=t.Bars(opt.Daily);
            var analysis=Indicators.Analyze(bars,opt.Mode);
            Chart(t,bars,analysis);
            for(int i=0;i<5;i++)
            {
                var key=Preferences.Modes[i];
                string[] titles={"均线 MA","MACD","RSI","布林带","KDJ"};
                Choice(titles[i],15+i*69,296,66,opt.Mode==key,()=>{opt.Mode=key; Changed();},key+"  ·  按 "+(i+1)+" 切换");
            }
            AdviceStrip(t,bars,analysis);
            WatchRows();
        }
        void WatchRows()
        {
            int total=opt.Symbols.Length;
            Txt("自选",17,388,13,Ink,true);
            Txt(total.ToString(),51,388,11.5,Muted,true);
            if (total>Rows) Txt((offset+1)+" – "+Math.Min(total,offset+Rows)+"  /  "+total,79,388,11,Muted);
            bool hovered=Zone(271,375,87,26,()=>Page("list"),"添加、排序或移除自选   Ctrl + L");
            Txt("＋ 管理自选",354,388,12,hovered ? Ink : Accent,true,-1);
            for(int i=0;i<Rows && i+offset<total;i++)
            {
                string code=opt.Symbols[offset+i];
                Ticker t=feed.Stocks[code];
                var q=t.Last;
                int y=414+29*i;
                bool over=Zone(11,y-14,349,28,()=>SelectStock(code),QuoteHint(t));
                bool active = code==opt.Selected;
                if(over || active) Box(10,y-13,351,27,6,active ? Fade(Accent,.09) : Tint(.06));
                if(active) Box(10,y-7,2.5,14,1.25,Accent);
                Txt(NameOf(t),19,y,13,active && !ClearMode ? Accent : Ink,true,0,97);
                Txt(CodeText(code),122,y,11,Muted);
                if(Warn(t)) Dot(204,y,2.3,Gold);
                Txt(Price(q),268,y,13.5,Ink,true,-1,57);
                Box(281,y-10,73,21,5,Fade(Gain(q),.105));
                Txt(q==null && t.Error!=null ? "异常" : Percent(q),317.5,y,12.5,Gain(q),true,1,71);
            }
            ScrollBar(402,113,total,Rows,offset);
        }
    }
}
