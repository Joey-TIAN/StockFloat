using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace StockFloat
{
    internal sealed partial class Desk
    {
        // Reuse the calculation while the mouse moves across an unchanged chart.
        sealed class Evaluation
        {
            public Quote Last;
            public List<Bar> Minutes, Daily;
            public bool DailyOnly;
            public string Mode;
            public Guidance Value;
        }
        readonly Dictionary<string,Evaluation> evaluations = new Dictionary<string,Evaluation>();

        static string PeriodLabel(Ticker t, bool daily)
        {
            bool closed=t.Last!=null && Trading.Minute(t.Last.Time)>=900;
            return (daily ? "日 K" : "分时 + 日 K")+(closed ? " · 收盘" : " · 盘中试算");
        }
        string PeriodLabel(Ticker t) { return PeriodLabel(t,opt.Daily); }

        static Guidance Pending(string reason)
        {
            return new Guidance { Title="等待确认", Reason=reason,
                Detail="只有报价和走势数据都已更新时才判断仓位倾向。\n请核对顶部报价时间，按 F5 可重新获取行情。" };
        }
        static bool RecentSession(Quote q, DateTime now)
        {
            if (!Trading.Traded(q) || Trading.Stale(q,now) || q.Time>now.AddMinutes(1)) return false;
            var session=now.Date;
            if (Trading.Minute(now)<555) session=session.AddDays(-1);
            while(!Trading.Weekday(session)) session=session.AddDays(-1);
            if (q.Time.Date!=session || Trading.Minute(q.Time)<570) return false;
            if ((now.Date>session || Trading.Minute(now)>900) && Trading.Minute(q.Time)<900) return false;
            return now.Date!=session || Trading.Minute(now)<=690 || Trading.Minute(now)>=780 || Trading.Minute(q.Time)>=690;
        }
        Guidance Assess(Ticker t, List<Bar> bars, string mode)
        {
            var q=t.Last;
            if (t.Error!=null || !t.Received) return Pending(t.Error==null ? "正在核对最新报价" : "报价异常，暂停判断");
            if (!RecentSession(q,Trading.Now)) return Pending("报价过旧或暂无成交");
            if (t.DailyError!=null || (!opt.Daily && t.MinuteError!=null)) return Pending("走势获取失败，等待重试");
            if (!t.GotDaily || (!opt.Daily && !t.GotMinutes)) return Pending("正在核对走势数据");
            if (bars.Count==0 || bars.Last().Time.Date!=q.Time.Date ||
                Math.Abs(bars.Last().Close-q.Price)>0.000001) return Pending("走势与报价尚未同步");
            if (!opt.Daily && bars.Count<t.Cache.Minutes.Count) return Pending("分时有缺口，等待回补");
            if (t.Cache.Daily.Count==0 || (q.Time.Date-t.Cache.Daily.Last().Time.Date).TotalDays>7)
                return Pending("日线记录未更新");
            Evaluation cached;
            if(evaluations.TryGetValue(t.Code,out cached) && cached.Mode==mode && cached.DailyOnly==opt.Daily
                && cached.Last==q && cached.Daily==t.Cache.Daily && (opt.Daily || cached.Minutes==t.Cache.Minutes))
                return cached.Value;
            var dayBars=opt.Daily ? bars : t.Bars(true);
            if(dayBars.Count==0 || dayBars.Last().Time.Date!=q.Time.Date || Math.Abs(dayBars.Last().Close-q.Price)>0.000001)
                return Pending("日线与报价尚未同步");
            var day=Guidance.Evaluate(dayBars,mode,true,Trading.Minute(q.Time)>=900);
            var result=opt.Daily ? day : Guidance.Combine(Guidance.Evaluate(bars,mode,false),day);
            evaluations[t.Code]=new Evaluation {Last=q,Daily=t.Cache.Daily,Minutes=t.Cache.Minutes,
                DailyOnly=opt.Daily,Mode=mode,Value=result};
            return result;
        }

        SolidColorBrush AdviceColor(Guidance advice)
        {
            if (advice.Tone!=0) return Direction(advice.Tone);
            if (advice.Title=="继续持有") return Blue;
            if (advice.Title=="暂缓加仓") return Gold;
            return Muted;
        }
        void SignalMark(double cx,double cy,int sign,SolidColorBrush color)
        {
            for(int i=-2;i<=2;i+=4)
            {
                if(ClearMode) PathLine(Keyline,3.5,cx-3,cy+i+sign,cx,cy+i-2*sign,cx+3,cy+i+sign);
                PathLine(color,1.8,cx-3,cy+i+sign,cx,cy+i-2*sign,cx+3,cy+i+sign);
            }
        }
        void AdviceStrip(Ticker t,List<Bar> bars,Signal analysis)
        {
            if (!opt.ShowSignals)
            {
                bool warn=Warn(t);
                string title=warn ? State(t) : analysis.Title;
                string detail=warn ? QuoteHint(t) : analysis.Detail;
                Zone(15,326,342,49,null,detail);
                Box(15,326,342,49,8,Fade(warn ? Gold : Accent,.07));
                Txt(title,26,341,13,warn ? Gold : Accent,true,0,315);
                Txt(warn ? "请核对报价时间，按 F5 刷新" : detail ?? analysis.Values,
                    26,361,11.5,Muted,false,0,315);
                return;
            }
            var result=Assess(t,bars,opt.Mode);
            DrawAdvice(result,PeriodLabel(t),analysis.Title);
        }
        void DrawAdvice(Guidance result,string period,string indicator)
        {
            var color=AdviceColor(result);
            bool hovered=Zone(15,326,342,49,()=>Page("advice"),result.Detail+"\n\n点击查看完整依据与风险条件");
            Box(15,326,342,49,8,Fade(color,(hovered ? .14 : .084)+(result.Strong ? .075 : 0)));
            Box(15,338,result.Strong ? 4 : 3,25,1.5,color);
            if (result.Strong) SignalMark(28,341,result.Tone,color);
            double start=result.Strong ? 37 : 26;
            double tw=Txt(result.Title,start,341,result.Strong ? 17.5 : 14.5,color,true,0,113,result.Strong);
            Txt(result.Reason,start+tw+12,341,12,Ink,false,0,333-start-tw);
            Txt(period+"   ·   "+indicator,26,362,11.5,Muted,false,0,245);
            Txt("看依据  ›",345,362,11.5,color,true,-1);
        }
        void AdvicePane()
        {
            PageHeader("持仓参考");
            var t=feed.Current;
            if (t==null) { Button("返回行情",17,468,338,38,()=>Page("home")); return; }
            var q=t.Last;
            Txt(NameOf(t),18,65,16,Ink,true,0,144);
            Txt(Price(q),180,65,15,Gain(q),true,-1,75);
            Txt(State(t)+(q==null ? "" : "  "+q.Time.ToString("MM/dd HH:mm:ss")),354,65,11.5,Warn(t) ? Gold : Muted,false,-1,162);
            var advice=Assess(t,t.Bars(opt.Daily),opt.Mode);
            var color=AdviceColor(advice);
            Box(16,86,340,66,9,Fade(color,advice.Strong ? .17 : .1));
            if (advice.Strong) SignalMark(31,106,advice.Tone,color);
            Txt(advice.Title,advice.Strong ? 43 : 28,106,advice.Strong ? 21 : 17,color,true,0,153,advice.Strong);
            Txt(PeriodLabel(t),343,105,12,Muted,false,-1);
            Txt(advice.Reason,28,133,13,Ink);
            var f=new FormattedText(advice.Detail,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,
                Normal,12.5,Ink,VisualTreeHelper.GetDpi(face).PixelsPerDip);
            f.MaxTextWidth=332;
            f.LineHeight=18;
            f.MaxLineCount=11;
            f.Trimming=TextTrimming.CharacterEllipsis;
            canvas.DrawText(f,new Point(20,164));
            Zone(16,161,340,201,null,advice.Detail);
            Line(18,370,354,370,Tint(.09));
            for (int i=0;i<Preferences.Modes.Length;i++)
            {
                string mode=Preferences.Modes[i];
                Choice(mode,15+i*69,381,66,mode==opt.Mode,()=>{opt.Mode=mode; Changed();});
            }
            Txt("按已有持仓解读，未计入成本、仓位和风险承受能力。",18,426,11.5,Muted);
            Txt("信号来自技术规则，盘中可能改变，仅供参考。",18,446,11.5,Muted);
            Button("返回行情",17,468,338,38,()=>Page("home"),true);
        }
    }
}
