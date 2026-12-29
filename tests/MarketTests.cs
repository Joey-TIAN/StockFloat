using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace StockFloat
{
    internal static class MarketTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        static void Offline()
        {
            Check(Market.Normalize("603893") == "sh603893", "SH");
            Check(Market.Normalize(" SH000001 ") == "sh000001", "SH index");
            Check(Market.Normalize("000001") == "sz000001", "SZ");
            Check(Market.Normalize("159915.SZ") == "sz159915", "ETF");
            Check(Market.Normalize("920118") == "bj920118", "BJ");
            foreach (string bad in new string[] { null, "", "sh123", "111111?bar", "hk123456", "000001,sh000001" })
                Check(Market.Normalize(bad) == null, "bad symbol");

            string sym = "sh600000";
            string[] fields = new string[38];
            fields[1] = "浦发银行"; fields[2] = "600000"; fields[3] = "10.50";
            fields[4] = "9.75"; fields[5] = "10.0"; fields[6] = "3";
            fields[30] = "20240816150001"; fields[33] = "10.73"; fields[34] = "9.99";
            fields[35] = "10.5/3/3100";
            Func<Dictionary<string, Quote>> parse = () => Market.ParseQuotes(
                "v_sh600000=\"" + String.Join("~", fields) + "\";v_sh000001=\"\";", false, new[] { sym });
            var q = parse()[sym];
            Check(q.Name == "浦发银行" && q.Price == 10.5 && q.Previous == 9.75 && q.High == 10.73 && q.Low == 9.99
                && q.Volume == 3 && q.Amount == 3100 && q.Time == new DateTime(2024, 8, 16, 15, 0, 1), "Tencent quote");
            fields[30] = "";
            Check(parse().Count == 0, "missing timestamp");
            fields[30] = "20240816092501"; fields[3] = "0"; fields[5] = "0"; fields[6] = "0";
            Check(parse()[sym].Price == 0, "no trades");
            fields = new string[32];
            fields[0] = "浦发银行"; fields[3] = "10.50"; fields[8] = "12345";
            fields[30] = "2024-08-16"; fields[31] = "15:00:01";
            var sina = Market.ParseQuotes("var hq_str_sh600000=\"" + String.Join(",", fields) + "\";",
                true, new[] { sym })[sym];
            Check(sina.Price == q.Price && sina.Time == q.Time && sina.Volume == 123.45, "Sina quote");

            string minutes = @"{""data"":{""sh600000"":{""data"":[
                {""date"":""20240815"",""data"":[""0930 9.50 5""]},
                {""date"":""20240816"",""data"":[""0930 9.56 2 1900"", ""0931 9.59 8 7650"", ""0931 9.6 9 8600"",
                ""1150 0.01 2 100"", ""1500 10.50 30 30000"", ""1501 10.50 31 31050""]}]}}}";
            var m = Market.ParseMinutes(minutes, sym);
            Check(m.Count == 3 && m[0].Time.Day == 16 && m[1].Close == 9.6 && m[1].High == 9.6
                && m[1].Volume == 7 && m[1].Amount == 6700 && m.Sum(b => b.Volume) == 30
                && m.Sum(b => b.Amount) == 30000, "minute samples");
            string daily = @"{""data"":{""sh600000"":{""qfqday"":[
                [""2024-08-16"",""10"",""10.50"",""11"",""9"",""5""],
                [""2024-08-15"",""9.50"",""9.75"",""10"",""9"",""4""],
                [""2024-08-14"",""9.50"",""9.75"",""7"",""9"",""4""]]}}}";
            var d = Market.ParseDaily(daily, sym);
            Check(d.Count == 2 && d[1].Time.Day == 16 && d[1].High == 11 && d[1].Close == 10.5
                && d[1].Volume == 5 && d[1].Low == 9, "daily candles");
            Check(Market.ParseDaily(daily.Replace("qfqday", "day"), sym).Count == 2, "raw day");
            string east = @"{""data"":{""code"":""920118"",""market"":0,
                ""klines"":[""2024-08-15,15.15,15.28,15.37,15.13,598,912367.41""]}}";
            var bj = Market.ParseEastDaily(east, "bj920118");
            Check(bj[0].Close == 15.28 && bj[0].Volume == 598 && bj[0].Amount == 912367.41, "BSE daily");
            bool failed = false;
            try { Market.ParseMinutes("{\"data\":{}}", sym); }
            catch (IOException) { failed = true; }
            Check(failed, "no data");
        }

        static void Live()
        {
            string[] symbols = { "sh603893", "sz300458", "sh000001", "sz399006", "sh512480", "sz159915", "bj920118" };
            var first = Market.FetchQuotes(symbols);
            var backup = Market.RequestQuotes(symbols, true);
            var second = Market.RequestQuotes(symbols, false);
            foreach (var s in new[] { "sh603893", "sz300458", "bj920118" })
            {
                var east = Market.EastDaily(s);
                Check(east.Count > 20, "daily backup " + s);
                Console.WriteLine("Eastmoney {0} {1} {2:s} {3}", s, east.Count, east.Last().Time, east.Last().Close);
            }
            foreach (var s in symbols)
            {
                Check(first.ContainsKey(s) && backup.ContainsKey(s) && second.ContainsKey(s), "missing " + s);
                var q = second[s];
                Console.WriteLine("{0} {1} {2:s} {3} volume={4}, backup {5:s} {6} volume={7}",
                    s, q.Name, q.Time, q.Price, q.Volume, backup[s].Time, backup[s].Price, backup[s].Volume);
            }
            Parallel.ForEach(symbols, new ParallelOptions { MaxDegreeOfParallelism = 3 }, s =>
            {
                var m = Market.FetchMinutes(s);
                var d = Market.FetchDaily(s);
                Check(m.Count > 0 && d.Count > 0, "missing bars: " + s);
                Console.WriteLine("{0} minutes {1} {2:s} {3} volume={4}; daily {5} {6:s} {7} volume={8}",
                    s, m.Count, m.Last().Time, m.Last().Close, m.Sum(b => b.Volume),
                    d.Count, d.Last().Time, d.Last().Close, d.Last().Volume);
            });
        }

        public static int Main(string[] args)
        {
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Offline();
                Console.WriteLine("Market offline tests passed");
                if (args.Contains("--live"))
                {
                    Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                    Live();
                    Console.WriteLine("Market live tests passed");
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
