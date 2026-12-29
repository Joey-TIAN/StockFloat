using System;
using System.Collections.Generic;

namespace StockFloat
{
    internal static class IndicatorTests
    {
        private static int checks;

        private static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("Failed: " + label);
            ++checks;
        }

        private static void Near(double actual, double expected, string label)
        {
            Check(Math.Abs(actual - expected) < 1e-8,
                label + " (expected " + expected + ", got " + actual + ")");
        }

        private static Bar Point(double close)
        {
            return new Bar { Open = close, High = close, Low = close, Close = close };
        }

        private static List<Bar> Make(int n, double start, double step)
        {
            var bars = new List<Bar>();
            for (int i = 0; i < n; ++i) bars.Add(Point(start + step * i));
            return bars;
        }

        private static void CheckDataHandling(string mode, int warmup)
        {
            Signal empty = Indicators.Analyze(null, mode);
            Check(empty.Plot.Length == 0 && empty.Tone == 0, mode + " empty");
            var flat = Make(warmup - 1, 3.01, 0);
            Signal pending = Indicators.Analyze(flat, mode);
            Check(pending.Tone == 0 && pending.Title == "样本不足", mode + " warmup");
            flat.Add(Point(3.01));
            Signal ready = Indicators.Analyze(flat, mode);
            Check(ready.Tone == 0 && ready.Title != pending.Title, mode + " flat");
            Check(ready.Plot.Length == warmup && ready.Plot2.Length == warmup &&
                ready.Plot3.Length == warmup, mode + " output aligns to input");
            if (mode == "KDJ" || mode == "RSI") Near(ready.Plot[warmup - 1], 50, mode + " flat neutral");
            double[] last = mode == "RSI" ? ready.Plot : ready.Plot3;
            Check(double.IsNaN(last[warmup - 2]) && !double.IsNaN(last[warmup - 1]), mode + " first output");

            foreach (Bar invalid in new[] { null, Point(0), Point(-100), Point(double.NaN), Point(double.PositiveInfinity) })
            {
                flat.Add(invalid);
                Signal gap = Indicators.Analyze(flat, mode);
                Check(gap.Title == "数据缺失" && gap.Tone == 0 &&
                    double.IsNaN(gap.Plot[flat.Count - 1]), mode + " gap");
            }
            var good = Make(warmup, 20, 1);
            flat.AddRange(good);
            Signal resumed = Indicators.Analyze(flat, mode);
            Signal clean = Indicators.Analyze(good, mode);
            Near(resumed.Plot[flat.Count - 1], clean.Plot[warmup - 1], mode + " gap reset");
            Check(resumed.Title == clean.Title && resumed.Values == clean.Values, mode + " no cross-gap state");
        }

        public static void Main()
        {
            CheckDataHandling("MA", 20);
            CheckDataHandling("MACD", 34);
            CheckDataHandling("RSI", 15);
            CheckDataHandling("BOLL", 20);
            CheckDataHandling("KDJ", 9);

            var trend = Make(20, 1, 1);
            Signal ma = Indicators.Analyze(trend, "MA");
            Near(ma.Plot[19], 18, "MA5");
            Near(ma.Plot2[19], 15.5, "MA10");
            Near(ma.Plot3[19], 10.5, "MA20");
            Check(ma.Tone == 1 && Indicators.Analyze(Make(20, 20, -1), "MA").Tone == -1, "MA alignment");
            Signal boll = Indicators.Analyze(trend, "BOLL");
            Near(boll.Plot[19], 10.5, "BOLL mid");
            Near(boll.Plot2[19], 10.5 + 2 * Math.Sqrt(33.25), "BOLL upper");
            Near(boll.Plot3[19], 10.5 - 2 * Math.Sqrt(33.25), "BOLL lower");

            // For a linear ramp of slope 1, seeded EMA12 and EMA26 lag by 5.5 and 12.5.
            var ramp = Make(34, 1, 1);
            Signal macd = Indicators.Analyze(ramp, "MACD");
            Near(macd.Plot[25], 7, "MACD first DIF");
            Near(macd.Plot2[33], 7, "MACD first DEA");
            Near(macd.Plot3[33], 0, "MACD first histogram");
            ramp.Add(Point(36));
            Signal jump = Indicators.Analyze(ramp, "MACD");
            double step = 2.0 / 13 - 2.0 / 27;
            Near(jump.Plot[34], 7 + step, "DIF shock");
            Near(jump.Plot2[34], 7 + step * 0.2, "DEA shock");
            Near(jump.Plot3[34], step * 1.6, "MACD double histogram");
            ramp[34] = Point(34);
            Signal drop = Indicators.Analyze(ramp, "MACD");
            Check(jump.Title == "快线上穿" && drop.Title == "快线下穿", "replace provisional bar");
            Near(drop.Plot3[34], -step * 1.6, "MACD replacement");
            Near(drop.Plot[33], jump.Plot[33], "past data unchanged");
            ramp.Add(Point(34));
            Check(Indicators.Analyze(ramp, "MACD").Title == "负柱放大", "negative histogram widens");
            ramp[35] = Point(37);
            Check(Indicators.Analyze(ramp, "MACD").Title == "快线上穿", "negative to positive");
            ramp[35] = Point(36);
            Check(Indicators.Analyze(ramp, "MACD").Title == "负柱缩短", "negative histogram shrinks");

            var alternating = new List<Bar>();
            for (int i = 0; i < 15; i++) alternating.Add(Point(10 + i % 2));
            alternating.Add(Point(12));
            Signal rsi = Indicators.Analyze(alternating, "RSI");
            Near(rsi.Plot[14], 50, "RSI equal moves");
            Near(rsi.Plot[15], 100 * 8.5 / 15, "RSI Wilder smoothing");
            Near(Indicators.Analyze(trend, "RSI").Plot[19], 100, "RSI all up");
            Near(Indicators.Analyze(Make(15, 20, -1), "RSI").Plot[14], 0, "RSI all down");
            Check(double.IsNaN(rsi.Plot2[15]) && double.IsNaN(rsi.Plot3[15]), "RSI no extra series");

            var range = Make(9, 108, 0);
            range[0].Low = 100;
            range[0].High = 110;
            range.Add(Point(109));
            Signal kdj = Indicators.Analyze(range, "KDJ");
            Near(kdj.Plot[8], 60, "K from 9-bar highs/lows");
            Near(kdj.Plot2[8], 160.0 / 3, "D from K");
            Near(kdj.Plot3[8], 220.0 / 3, "J from K and D");
            Near(kdj.Plot[9], 220.0 / 3, "K drops old range");
            range[9].High = 99;
            Check(Indicators.Analyze(range, "KDJ").Title == "数据缺失", "invalid high");
            Check(Indicators.Analyze(range, "MA").Title == "样本不足", "MA uses only closes");
            Console.WriteLine("Indicator tests passed: {0} assertions.", checks);
        }
    }
}
