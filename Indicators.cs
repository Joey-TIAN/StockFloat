using System;
using System.Collections.Generic;
using System.Globalization;

namespace StockFloat
{
    // Recalculate from the supplied history, including the in-progress final bar.
    // Replacing a quote within the same interval therefore never adds an observation.
    internal static class Indicators
    {
        public static Signal Analyze(IList<Bar> bars, string mode)
        {
            int count = bars == null ? 0 : bars.Count;
            var s = new Signal {
                Plot = new double[count], Plot2 = new double[count], Plot3 = new double[count],
                Title = "等待行情", Detail = "获取走势数据后开始计算", Values = ""
            };
            for (int i = 0; i < count; ++i)
                s.Plot[i] = s.Plot2[i] = s.Plot3[i] = double.NaN;
            if (count == 0) return s;

            int required;
            switch (mode)
            {
                case "MA": case "BOLL": required = 20; break;
                case "MACD": required = 34; break;
                case "RSI": required = 15; break;
                case "KDJ": required = 9; break;
                default: return Result(s, 0, "未知指标", "请选择已有指标");
            }

            // Reset recursive indicators at a data gap. Keep valid earlier segments
            // for the chart and only use the last segment for the displayed state.
            int run = 0;
            double fast = 0, slow = 0, dea = 0, gain = 0, loss = 0, k = 50, d = 50;
            for (int i = 0; i < count; ++i)
            {
                Bar b = bars[i];
                if (b == null || !Price(b.Close) || (mode == "KDJ" &&
                    (!Price(b.High) || !Price(b.Low) || b.Low > b.Close || b.High < b.Close)))
                {
                    run = 0;
                    fast = slow = dea = gain = loss = 0;
                    k = d = 50;
                    continue;
                }

                ++run;
                switch (mode)
                {
                    case "MA":
                        if (run >= 5) s.Plot[i] = Mean(bars, i, 5);
                        if (run >= 10) s.Plot2[i] = Mean(bars, i, 10);
                        if (run >= 20) s.Plot3[i] = Mean(bars, i, 20);
                        break;
                    case "BOLL":
                        if (run < 20) break;
                        double mid = Mean(bars, i, 20);
                        double sum = 0;
                        for (int j = i - 19; j <= i; ++j)
                        {
                            double delta = bars[j].Close - mid;
                            sum += delta * delta;
                        }
                        double offset = 2 * Math.Sqrt(sum / 20);
                        s.Plot[i] = mid;
                        s.Plot2[i] = mid + offset;
                        s.Plot3[i] = mid - offset;
                        break;
                    case "MACD":
                        // Seed each EMA with its own first full simple average.
                        if (run == 12) fast = Mean(bars, i, 12);
                        if (run > 12) fast += (b.Close - fast) * (2.0 / 13);
                        if (run < 26) break;
                        if (run == 26) slow = Mean(bars, i, 26);
                        else slow += (b.Close - slow) * (2.0 / 27);
                        double dif = fast - slow;
                        s.Plot[i] = dif;
                        if (run <= 34) dea += dif / 9;
                        else dea += (dif - dea) * 0.2;
                        if (run < 34) break;
                        s.Plot2[i] = dea;
                        s.Plot3[i] = 2 * (dif - dea);
                        break;
                    case "RSI":
                        if (run == 1) break;
                        double move = b.Close - bars[i - 1].Close;
                        double up = Math.Max(move, 0), down = Math.Max(-move, 0);
                        // Wilder's initial averages use 14 changes (15 closes).
                        if (run <= 15)
                        {
                            gain += up / 14;
                            loss += down / 14;
                        }
                        else
                        {
                            gain = (13 * gain + up) / 14;
                            loss = (13 * loss + down) / 14;
                        }
                        if (run >= 15)
                            s.Plot[i] = gain + loss == 0 ? 50 : 100 * gain / (gain + loss);
                        break;
                    case "KDJ":
                        if (run < 9) break;
                        double low = b.Low, high = b.High;
                        for (int j = i - 8; j < i; ++j)
                        {
                            low = Math.Min(low, bars[j].Low);
                            high = Math.Max(high, bars[j].High);
                        }
                        double rsv = high == low ? 50 : 100 * (b.Close - low) / (high - low);
                        k = (2 * k + rsv) / 3;
                        d = (2 * d + k) / 3;
                        s.Plot[i] = k;
                        s.Plot2[i] = d;
                        s.Plot3[i] = 3 * k - 2 * d;
                        break;
                }
            }

            if (run == 0) return Result(s, 0, "数据缺失", "最近一根行情数据不完整，暂停计算");
            if (run < required)
            {
                s.Values = mode + "   " + run + " / " + required;
                return Result(s, 0, "样本不足", "还需 " + (required - run) + " 个有效周期");
            }
            return Describe(s, mode, bars[count - 1].Close);
        }

        private static bool Price(double value)
        {
            return value > 0 && !double.IsInfinity(value);
        }

        private static double Mean(IList<Bar> bars, int end, int n)
        {
            double sum = 0;
            for (int j = end - n + 1; j <= end; ++j) sum += bars[j].Close;
            return sum / n;
        }

        private static string Num(double value, int digits)
        {
            return value.ToString("F" + digits, CultureInfo.InvariantCulture);
        }

        // Suppress spurious ordering from floating point round-off on flat prices.
        private static int Compare(double a, double b)
        {
            double scale = Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
            return Math.Abs(a - b) <= 1e-10 * scale ? 0 : a.CompareTo(b);
        }

        private static Signal Result(Signal s, int tone, string title, string detail)
        {
            s.Tone = tone;
            s.Title = title;
            s.Detail = detail;
            return s;
        }

        private static Signal Describe(Signal s, string mode, double price)
        {
            int i = s.Plot.Length - 1;
            double a = s.Plot[i], b = s.Plot2[i], c = s.Plot3[i];
            int digits = price < 10 ? 3 : 2;
            if (mode == "RSI")
            {
                s.Values = "RSI14 " + Num(a, 2) + "   参考 30 / 70";
                if (a >= 70) return Result(s, 1, "动量处于高位", "RSI ≥ 70，高位可能持续");
                if (a <= 30) return Result(s, -1, "动量处于低位", "RSI ≤ 30，低位可能持续");
                if (a > 55) return Result(s, 1, "上涨动量偏强", "RSI 在 55 与 70 之间");
                if (a < 45) return Result(s, -1, "下跌动量偏强", "RSI 在 30 与 45 之间");
                return Result(s, 0, "动量均衡", "RSI 在 45 至 55 之间");
            }
            if (mode == "BOLL")
            {
                s.Values = "中 " + Num(a, digits) + "   上 " + Num(b, digits) + "   下 " + Num(c, digits);
                if (Compare(b, c) == 0) return Result(s, 0, "布林带重合", "近 20 个周期收盘价持平");
                if (Compare(price, b) >= 0) return Result(s, 1, "触及或高于上轨", "价格已到中轨上方两个标准差或更高");
                if (Compare(price, c) <= 0) return Result(s, -1, "触及或低于下轨", "价格已到中轨下方两个标准差或更低");
                if (Compare(price, a) > 0) return Result(s, 1, "位于通道上半区", "价格在中轨与上轨之间");
                if (Compare(price, a) < 0) return Result(s, -1, "位于通道下半区", "价格在下轨与中轨之间");
                return Result(s, 0, "位于中轨", "价格与 20 周期均值持平");
            }

            int side = Compare(a, b);
            bool hasPrevious = !double.IsNaN(s.Plot2[i - 1]);
            int previous = hasPrevious ? Compare(s.Plot[i - 1], s.Plot2[i - 1]) : side;
            bool crossUp = side > 0 && previous <= 0;
            bool crossDown = side < 0 && previous >= 0;
            if (mode == "MA")
            {
                s.Values = "MA5 " + Num(a, digits) + "   MA10 " + Num(b, digits) + "   MA20 " + Num(c, digits);
                string position = Compare(price, c) > 0 ? "价格在 MA20 上方" :
                    Compare(price, c) < 0 ? "价格在 MA20 下方" : "价格与 MA20 持平";
                if (crossUp) return Result(s, 1, "短均线上穿", "MA5 上穿 MA10，" + position);
                if (crossDown) return Result(s, -1, "短均线下穿", "MA5 下穿 MA10，" + position);
                if (side > 0 && Compare(b, c) > 0) return Result(s, 1, "均线多头排列", "MA5 > MA10 > MA20");
                if (side < 0 && Compare(b, c) < 0) return Result(s, -1, "均线空头排列", "MA5 < MA10 < MA20");
                if (side == 0 && Compare(b, c) == 0) return Result(s, 0, "三条均线重合", position);
                return Result(s, 0, "均线方向不明", position);
            }
            if (mode == "MACD")
            {
                int precision = price < 10 ? 4 : 3;
                s.Values = "DIF " + Num(a, precision) + "   DEA " + Num(b, precision) + "   柱 " + Num(c, precision);
                string axis = Compare(a, 0) > 0 ? "快线在零轴上方" :
                    Compare(a, 0) < 0 ? "快线在零轴下方" : "快线位于零轴";
                if (crossUp) return Result(s, 1, "快线上穿", "DIF 上穿 DEA，" + axis);
                if (crossDown) return Result(s, -1, "快线下穿", "DIF 下穿 DEA，" + axis);
                if (side != 0 && hasPrevious)
                {
                    int growth = Compare(Math.Abs(c), Math.Abs(s.Plot3[i - 1]));
                    string direction = side > 0 ? "正柱" : "负柱";
                    string change = growth > 0 ? "放大" : growth < 0 ? "缩短" : "持平";
                    string relation = side > 0 ? "DIF 高于 DEA" : "DIF 低于 DEA";
                    return Result(s, side, direction + change, relation + "，" + axis);
                }
                if (side > 0) return Result(s, 1, "柱值为正", "DIF 高于 DEA，" + axis);
                if (side < 0) return Result(s, -1, "柱值为负", "DIF 低于 DEA，" + axis);
                return Result(s, 0, "快慢线重合", axis);
            }

            s.Values = "K " + Num(a, 2) + "   D " + Num(b, 2) + "   J " + Num(c, 2);
            string area = b >= 80 ? "D 在高位区" : b <= 20 ? "D 在低位区" : "D 在 20 至 80 之间";
            if (crossUp) return Result(s, 1, "K 线上穿 D 线", area);
            if (crossDown) return Result(s, -1, "K 线下穿 D 线", area);
            if (side > 0) return Result(s, 1, "K 线高于 D 线", area);
            if (side < 0) return Result(s, -1, "K 线低于 D 线", area);
            return Result(s, 0, "K 与 D 重合", area);
        }
    }
}
