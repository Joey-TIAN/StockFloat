using System;
using System.Collections.Generic;
using System.Globalization;

namespace StockFloat
{
    // These are transparent display rules. None of the thresholds come from
    // an account, a fitted model or a prediction of the next price.
    internal sealed class Guidance
    {
        public string Title, Reason, Detail;
        public int Tone;
        public bool Strong;
        public string ShortTitle { get { return Strong ? (Tone>0 ? "强烈买入" : "强烈卖出") : Title; } }

        // Kept separate from Tone (a display color). A minute chart can confirm
        // a daily setup without independently recommending a position change.
        enum State { Missing, Mixed, Hold, Positive, Negative, Avoid }
        State state;

        static Guidance Result(State state, string title, string reason, string detail)
        {
            return new Guidance { state = state, Title = title, Reason = reason, Detail = detail };
        }

        static Guidance Position(State state, bool strong, string reason, string detail)
        {
            bool buy=state==State.Positive;
            string title=strong ? (buy ? "强烈建议买入" : "强烈建议卖出") : (buy ? "建议加仓" : "建议卖出");
            var result=Result(state,title,reason,detail);
            result.Tone=buy ? 1 : -1;
            result.Strong=strong;
            return result;
        }

        static Guidance Wait(string reason, string detail)
        {
            return Result(State.Missing, "等待确认", reason, detail);
        }

        static bool Valid(double v) { return v > 0 && !double.IsInfinity(v); }

        static bool Bullish(int n, IList<Bar> bars, Signal ma, Signal macd, Signal rsi, Signal bands)
        {
            double p = bars[n].Close;
            // Compare against a price-scaled tolerance to reject roundoff on flat series.
            double eps = p * 1e-9;
            return ma.Plot[n] > ma.Plot2[n]+eps && ma.Plot2[n] > ma.Plot3[n]+eps &&
                ma.Plot3[n] > ma.Plot3[n-1]+eps && p > ma.Plot2[n]+eps &&
                macd.Plot3[n] > eps && macd.Plot[n] > eps &&
                rsi.Plot[n] >= 52 && rsi.Plot[n] < 68 && p < bands.Plot2[n] &&
                p < ma.Plot3[n]*1.05 && p < bars[n-1].Close*1.04;
        }

        static bool Bearish(int n, IList<Bar> bars, Signal ma, Signal macd, Signal rsi)
        {
            double p=bars[n].Close;
            double eps=p*1e-9;
            return ma.Plot[n]<ma.Plot2[n]-eps && ma.Plot2[n]<ma.Plot3[n]-eps &&
                ma.Plot3[n]<ma.Plot3[n-1]-eps && p<ma.Plot2[n]-eps &&
                macd.Plot3[n]<-eps && macd.Plot[n]<-eps && rsi.Plot[n]<45;
        }

        public static Guidance Evaluate(IList<Bar> bars, string mode, bool daily, bool closed=true)
        {
            if (mode!="MA" && mode!="MACD" && mode!="RSI" && mode!="BOLL" && mode!="KDJ")
                return Wait("请选择技术指标", "请选择 MA、MACD、RSI、BOLL 或 KDJ。");

            int i = bars == null ? -1 : bars.Count-1;
            int required = 35; // two MACD values and their corresponding MA/RSI readings
            string period = daily ? "日 K" : "分时";
            string label = period + " · " + mode;
            int run = 0;
            for (int j=i; j>=0; --j)
            {
                Bar b=bars[j];
                if (b==null || !Valid(b.Close)) break;
                if (mode=="KDJ" && (!Valid(b.Low) || !Valid(b.High) || b.Low>b.Close || b.High<b.Close)) break;
                run++;
            }
            if (run < required)
                return Wait("还需 " + (required-run) + " 个连续样本", label + "  ·  当前 " + run + " / 35\n需对比相邻两根 MACD 柱并核对均线与 RSI。");

            var ma = Indicators.Analyze(bars, "MA");
            var macd = Indicators.Analyze(bars, "MACD");
            var rsi = Indicators.Analyze(bars, "RSI");
            var bands = Indicators.Analyze(bars, "BOLL");
            Signal active = mode=="MA" ? ma : mode=="MACD" ? macd : mode=="RSI" ? rsi :
                mode=="BOLL" ? bands : Indicators.Analyze(bars,"KDJ");
            double price = bars[i].Close, prior = bars[i-1].Close, mean = ma.Plot3[i];
            double eps = price * 1e-9;
            double strength = rsi.Plot[i], h = macd.Plot3[i], prevH = macd.Plot3[i-1];
            bool rising = mean > ma.Plot3[i-1]+eps;
            bool above = price > mean+eps, below = price < mean-eps;
            string summary = label+"  ·  "+active.Title+"，"+active.Detail+"\n" +
                string.Format(CultureInfo.InvariantCulture, "MA20 {0:0.00#}    RSI {1:F1}    MACD 柱 {2:0.000#}\n",mean,strength,h);
            Func<State,string,string,string,Guidance> show =
                (s,t,r,d) => Result(s,t,r,summary+d);

            if (bands.Plot2[i]-bands.Plot3[i] <= eps)
                return show(State.Mixed,"等待确认","近 20 个周期价格持平","等待价格恢复波动，再确认均线方向。");

            bool weak = below && prior < ma.Plot3[i-1]-eps && mean < ma.Plot3[i-1]-eps &&
                ma.Plot[i] < ma.Plot2[i]-eps && price < ma.Plot2[i] && price <= prior &&
                strength < 45 && (h < -eps || macd.Plot[i] < -eps) && active.Tone <= 0;
            if (weak)
            {
                bool strong=daily && closed && run>=36 && price<prior-eps && price<ma.Plot[i]-eps &&
                    h<prevH-eps && active.Tone<0 && Bearish(i,bars,ma,macd,rsi) &&
                    Bearish(i-1,bars,ma,macd,rsi) && Bearish(i-2,bars,ma,macd,rsi);
                string why=strong ? "连续三期空头，负柱放大" : "连续两期低于 MA20，动量偏弱";
                string detail=strong ? "连续三日均线空头排列，DIF 与柱值均为负。\n若价格重回 MA10 或负柱收窄，重新评估。"
                    : "两期低于下行的 MA20，RSI 低于 45。\n低位易反复，重回 MA20 上方后重新评估。";
                return daily ? Position(State.Negative,strong,why,summary+detail) :
                    show(State.Negative,"暂缓加仓",why,detail);
            }
            if (daily && price <= prior*.95)
                return show(State.Avoid,"暂缓加仓","跌幅 ≥ 5%，等待企稳",
                    "跌幅触发 5% 风险阈值。观察能否企稳并收回 MA5。");
            if (strength <= 30 || price <= bands.Plot3[i])
                return show(State.Avoid,"暂缓加仓",strength <= 30 ? "RSI 低位，反弹尚需确认" : "触及下轨，等待企稳",
                    "低位可能持续，等价格回到带内且 RSI 回升。");
            if (strength >= 70 || price >= bands.Plot2[i] || price >= 1.05*mean || (daily && price >= 1.04*prior))
            {
                string why = strength >= 70 ? "RSI 高位，暂不追涨" : price >= bands.Plot2[i] ?
                    "价格触及上轨，暂不追涨" : price >= 1.05*mean ? "高出 MA20 至少 5%" : "涨幅 ≥ 4%，暂不追涨";
                return show(State.Avoid,"暂缓加仓",why,
                    "回落风险升高，等涨幅收敛、RSI 回到 70 以下并回到上轨内。");
            }

            // The selected indicator must independently support the current move.
            bool confirms = mode=="MA" ? price > ma.Plot[i]+eps :
                mode=="MACD" ? h > prevH+eps :
                mode=="RSI" ? strength > 55 && strength >= rsi.Plot[i-1] :
                mode=="BOLL" ? above && price < bands.Plot2[i] :
                active.Plot[i] > active.Plot2[i]+1e-8 && active.Plot[i] >= active.Plot[i-1] && active.Plot2[i] < 80;
            bool aligned = Bullish(i,bars,ma,macd,rsi,bands) && confirms &&
                prior > ma.Plot2[i-1] && price > prior+eps;
            if (aligned)
            {
                bool strong = daily && closed && run >= 36 && price > ma.Plot[i]+eps && h > prevH+eps &&
                    Bullish(i-1,bars,ma,macd,rsi,bands) && Bullish(i-2,bars,ma,macd,rsi,bands);
                string reason = strong ? "连续三期多头，正柱放大" : "均线多头，价格与动量偏强";
                string detail = "MA5 > MA10 > MA20，DIF 和柱值为正。\n跌回 MA10 下方、柱值转负或触及上轨时暂停加仓。";
                return daily ? Position(State.Positive,strong,reason,summary+detail) :
                    show(State.Positive,"继续持有",reason,detail);
            }
            if (above && rising && strength >= 45 && price >= ma.Plot2[i] && active.Tone >= 0)
                return show(State.Hold,"继续持有","守住上行的 MA20，等加仓确认",
                    "加仓条件尚未全部满足。若跌破 MA20，需重新评估持有条件。");
            if (below || active.Tone < 0 || h < -eps)
                return show(State.Avoid,"暂缓加仓",below ? "价格在 MA20 下方" :
                    active.Tone < 0 ? mode + " 偏弱，等待确认" : "MACD 柱值仍为负",
                    "关注价格能否企稳在 MA20 上方，并等待所选指标与动量转强。");
            return show(State.Mixed,"等待确认","趋势与动量尚未同步","短期信号易反复，等均线方向与动量一致。");
        }

        public static Guidance Combine(Guidance minutes, Guidance daily)
        {
            if (minutes==null || daily==null)
                return Wait("双周期数据未就绪", "等待分时和日 K 数据。");
            string detail = minutes.Detail+"\n\n"+daily.Detail;
            if (minutes.state==State.Missing || daily.state==State.Missing)
                return Wait(minutes.state==State.Missing ? "分时"+minutes.Reason : "日 K"+daily.Reason, detail);
            if (minutes.state==State.Positive && daily.state==State.Positive)
                return Position(State.Positive,daily.Strong,daily.Strong ? "日线连续走强，分时确认" : "日线偏强，分时同步走强",detail);
            if (minutes.state==State.Negative && daily.state==State.Negative)
                return Position(State.Negative,daily.Strong,daily.Strong ? "日线连续走弱，分时确认" : "日线与分时均走弱",detail);
            if (minutes.state==State.Avoid || minutes.state==State.Negative)
                return Result(State.Avoid,"暂缓加仓","分时 "+minutes.Reason,detail);
            if (daily.state==State.Avoid || daily.state==State.Negative)
                return Result(State.Avoid,"暂缓加仓","日线 "+daily.Reason,detail);
            if ((daily.state==State.Hold || daily.state==State.Positive) && minutes.state!=State.Mixed)
                return Result(State.Hold,"继续持有","双周期加仓条件尚未齐备",detail);
            return Result(State.Mixed,"等待确认","分时与日线方向待确认",detail);
        }
    }
}
