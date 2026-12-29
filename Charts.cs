using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace StockFloat
{
    internal sealed partial class Desk
    {
        static int TradingSlot(DateTime time)
        {
            int m = Trading.Minute(time);
            return Math.Max(0, Math.Min(241, m <= 690 ? m-570 : m-780+121));
        }

        void Chart(Ticker ticker, List<Bar> bars, Signal s)
        {
            bool daily = opt.Daily;
            int count = bars.Count;
            string historyError = daily ? ticker.DailyError : ticker.MinuteError;
            if (!daily && count>0 && count<ticker.Cache.Minutes.Count)
                historyError="分时有缺口，仅使用恢复后的连续样本";
            var q = ticker.Last;
            bool overlay = opt.Mode=="MA" || opt.Mode=="BOLL";
            bool hasDetail = !overlay && s.Plot2.Length>0 && !double.IsNaN(s.Plot[count-1]);
            if (count < 2)
            {
                string reason = ticker.Error ?? historyError ?? (ticker.HistoryBusy ? "正在获取走势…" : "等待更多行情样本");
                if (q!=null && Trading.Minute(q.Time)<570 && !daily && ticker.Error==null) reason="等待开盘后的分时数据";
                Txt(reason,186,192,13,Muted,false,1,332);
                Zone(60,168,252,50,()=>feed.Refresh(true),"重新获取行情");
                Txt(count>0 ? s.Values : "点击重试  ·  F5",186,226,11,Muted,false,1);
                return;
            }
            int first = daily ? Math.Max(0,count-55) : 0;
            int last = count-1;
            double left = 62, right = 352, top = 132, bottom = hasDetail ? 202 : 243;
            double dx=(right-left)/(daily ? Math.Max(18,count-first) : 241);
            Func<int,double> x = daily
                ? new Func<int,double>(i=>right-dx*(last-i+.5))
                : new Func<int,double>(i=>left+dx*TradingSlot(bars[i].Time));
            double lo=double.MaxValue, hi=double.MinValue;
            var plots = new []{s.Plot,s.Plot2,s.Plot3};
            for(int i=first;i<count;i++)
            {
                lo=Math.Min(lo,bars[i].Low);
                hi=Math.Max(hi,bars[i].High);
                if (!overlay) continue;
                foreach (var p in plots) if (!double.IsNaN(p[i])) { lo=Math.Min(lo,p[i]); hi=Math.Max(hi,p[i]); }
            }
            double reference=!daily && q!=null && q.Time.Date==bars[last].Time.Date && q.Previous>0 ? q.Previous : 0;
            double pad=Math.Max((hi-lo)*.08,Math.Max(hi*.0006,.001));
            hi+=pad;
            lo-=pad;
            if (reference>0 && Math.Abs(reference-(lo+hi)/2)<(hi-lo)*.22)
            {
                double dist=Math.Max(hi-reference,reference-lo);
                hi=reference+dist;
                lo=reference-dist;
            }
            Func<double,double> y=v=>bottom-(v-lo)/(hi-lo)*(bottom-top);
            for(int i=0;i<=2;i++)
            {
                double val=hi-i*.5*(hi-lo);
                double ypos=y(val);
                bool prev=reference>0 && Math.Abs(val-reference) < .000001;
                Txt(Px(ticker.Code,val),54,ypos,10.75,prev ? Ink : Muted,false,-1,48);
                Line(left,ypos,right,ypos,prev ? Tint(.25) : Tint(.085),1,prev);
            }
            if (reference>lo && reference<hi && Math.Abs(reference-(lo+hi)/2)>.000001)
                Line(left,y(reference),right,y(reference),Tint(.25),1,true);
            Line((left+right)/2,top,(left+right)/2,bottom,Tint(.06),1,true);
            if (daily)
            {
                for(int i=first;i<count;i++)
                {
                    var b=bars[i];
                    var ink=b.Close>=b.Open ? Up : Down;
                    double body=Math.Max(1.1,Math.Abs(y(b.Close)-y(b.Open)));
                    if(ClearMode)
                    {
                        Line(x(i),y(b.Low),x(i),y(b.High),Keyline,2.4);
                        Box(x(i)-dx*.33-.7,Math.Min(y(b.Close),y(b.Open))-.7,dx*.66+1.4,body+1.4,1,Keyline);
                    }
                    Line(x(i),y(b.Low),x(i),y(b.High),ink,1);
                    Box(x(i)-dx*.33,Math.Min(y(b.Close),y(b.Open)),dx*.66,body,.45,ink);
                }
            }
            else
            {
                var path=new StreamGeometry();
                using (var g=path.Open())
                {
                    g.BeginFigure(new Point(x(0),bottom),true,true);
                    for (int i=0;i<count;i++) g.LineTo(new Point(x(i),y(bars[i].Close)),true,true);
                    g.LineTo(new Point(x(last),bottom),true,true);
                }
                var fill=new LinearGradientBrush(Fade(Accent,.215).Color, Fade(Accent,.008).Color,90);
                canvas.DrawGeometry(fill,null,path);
                Plot(0,count,x,y,i=>bars[i].Close,Accent,1.65);
            }
            if (overlay)
            {
                Plot(first,count,x,y,i=>s.Plot[i],Gold,1.2);
                Plot(first,count,x,y,i=>s.Plot2[i],Violet,1.15);
                Plot(first,count,x,y,i=>s.Plot3[i],Blue,1.15);
            }
            else if (hasDetail) Oscillator(first,count,x,s,left,right,dx);
            if (!daily)
            {
                Dot(x(last),y(bars[last].Close),5.2,Fade(Accent,.18));
                Dot(x(last),y(bars[last].Close),2.6,Accent);
            }
            bool hover = Zone(left-4,top-8,right-left+9,128,null,null,Cursors.Cross);
            if (daily)
            {
                Txt(bars[first].Time.ToString("MM/dd"),left,259,10.5,Muted);
                Txt(bars[last].Time.ToString("MM/dd"),right,259,10.5,Muted,false,-1);
                if(count-first>14) Txt(bars[(first+last)/2].Time.ToString("MM/dd"),207,259,10.5,Muted,false,1);
            }
            else
            {
                Txt("09:30",left,259,10.5,Muted);
                Txt("11:30 / 13:00",207,259,10.5,Muted,false,1);
                Txt("15:00",right,259,10.5,Muted,false,-1);
            }
            string sampleDate=bars[last].Time.ToString("MM/dd");
            bool mismatch=q==null || q.Time.Date!=bars[last].Time.Date;
            Txt(daily ? (count-first)+" 日" : sampleDate,16,259,11,mismatch || historyError!=null ? Gold : Muted,true);
            if (hover)
            {
                int n=first;
                for(int i=first+1;i<count;i++) if (Math.Abs(x(i)-mouse.X)<Math.Abs(x(n)-mouse.X)) n=i;
                var b=bars[n];
                Line(x(n),top,x(n),245,Tint(.36),1,true);
                Dot(x(n),y(b.Close),3.3,Ink);
                double lx=Math.Max(16,Math.Min(239,x(n)-57));
                double ly=y(b.Close)>=(top+bottom)/2 ? top : bottom-24;
                Box(lx,ly,116,24,5,Card);
                Txt(b.Time.ToString(daily ? "MM/dd" : "HH:mm")+"    "+Px(ticker.Code,b.Close),lx+58,ly+12,12,Ink,true,1);
                string detail=daily ? "开 "+Px(ticker.Code,b.Open)+"    高 "+Px(ticker.Code,b.High)+"    低 "+Px(ticker.Code,b.Low)+"    收 "+Px(ticker.Code,b.Close)
                    : "分时价  "+Px(ticker.Code,b.Close) + (reference>0 ? "     较昨收  "+((b.Close/reference-1)*100).ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture)+"%" : "");
                Txt(detail,186,280,11.75,Ink,false,1,345);
            }
            else if(historyError!=null || mismatch)
            {
                Txt("图表截至 "+bars[last].Time.ToString(daily ? "yyyy/MM/dd" : "MM/dd HH:mm")+"  ·  "+(historyError ?? "请核对报价日期"),186,280,12,Gold,false,1,342);
            }
            else
            {
                string[] values = s.Values.Split(new[]{"   "},StringSplitOptions.RemoveEmptyEntries);
                if(values.Length==3)
                {
                    var colors=new[]{Gold,Violet,opt.Mode=="MACD" ? Direction(s.Plot3[last]) : Blue};
                    for(int j=0;j<3;j++)
                        Txt(values[j],j==0 ? 16 : j==1 ? 186 : 356,280,12,colors[j],true,j==0 ? 0 : j==1 ? 1 : -1,113);
                }
                else Txt(s.Values,186,280,12,Gold,true,1);
            }
        }
        void Plot(int first,int end,Func<int,double> x,Func<double,double> y,Func<int,double> series,Brush brush,double width)
        {
            var path=new StreamGeometry();
            using (var g=path.Open())
            {
                bool open=false;
                for(int i=first;i<end;++i)
                {
                    double value=series(i);
                    if (double.IsNaN(value)) { open=false; continue; }
                    var p=new Point(x(i),y(value));
                    if (!open) { g.BeginFigure(p,false,false); open=true; }
                    else g.LineTo(p,true,true);
                }
            }
            if(ClearMode) canvas.DrawGeometry(null,Stroke(Keyline,width+1.75),path);
            canvas.DrawGeometry(null,Stroke(brush,width),path);
        }
        void Oscillator(int first,int count,Func<int,double> x,Signal s,double x0,double x1,double dx)
        {
            bool macd=opt.Mode=="MACD", rsi=opt.Mode=="RSI";
            double low=0, high=macd ? 0 : 100;
            foreach(var p in new[]{s.Plot,s.Plot2,s.Plot3})
                for(int i=first;i<count;i++) if(!double.IsNaN(p[i])) { low=Math.Min(low,p[i]); high=Math.Max(high,p[i]); }
            if(macd) { high=Math.Max(Math.Max(high,-low),.00001); low=-high; }
            Func<double,double> y=v=>244-(v-low)/(high-low)*31;
            Txt(opt.Mode,53,228.5,10.5,Muted,true,-1);
            if(macd)
            {
                Line(x0,y(0),x1,y(0),Tint(.2));
                for(int i=first;i<count;i++)
                {
                    double v=s.Plot3[i];
                    if(double.IsNaN(v)) continue;
                    Line(x(i),y(0),x(i),y(v),Fade(Direction(v),.8),Math.Max(1,dx*.56));
                }
            }
            else
            {
                Line(x0,y(rsi ? 30 : 20),x1,y(rsi ? 30 : 20),Tint(.18),1,true);
                Line(x0,y(rsi ? 70 : 80),x1,y(rsi ? 70 : 80),Tint(.18),1,true);
                if(!rsi) Plot(first,count,x,y,i=>s.Plot3[i],Blue,1.05);
            }
            Plot(first,count,x,y,i=>s.Plot[i],Gold,1.2);
            if(!rsi) Plot(first,count,x,y,i=>s.Plot2[i],Violet,1.1);
        }
    }
}
