using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace StockFloat
{
    // All times are source-reported China local times. Volumes are in lots (手),
    // amounts in yuan. Quote totals are cumulative; individual Bars are incremental.
    internal static class Market
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly Encoding Gbk = Encoding.GetEncoding(936);
        const string HistoryHost = "https://web.ifzq.gtimg.cn/appstock/app/";

        static Market()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = Math.Max(6, ServicePointManager.DefaultConnectionLimit);
        }

        public static string Normalize(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) return null;
            string s = input.Trim().ToLowerInvariant();
            if (Regex.IsMatch(s, @"^[0-9]{6}\.(sh|sz|bj)$"))
                s = s.Substring(7) + s.Substring(0, 6);
            if (Regex.IsMatch(s, @"^(sh|sz|bj)[0-9]{6}$")) return s;
            if (!Regex.IsMatch(s, @"^[0-9]{6}$")) return null;
            if (s.StartsWith("920") || s[0] == '4' || s[0] == '8') return "bj" + s;
            if (s[0] == '5' || s[0] == '6') return "sh" + s;
            if (s[0] == '0' || s[0] == '1' || s[0] == '3') return "sz" + s;
            return null;
        }

        static string RequiredSymbol(string code)
        {
            string symbol = Normalize(code);
            if (symbol == null) throw new ArgumentException("请输入六位证券代码或带市场前缀的代码");
            return symbol;
        }

        internal static string Get(string url, Encoding encoding, string referer = "https://gu.qq.com/")
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockFloat/1.0";
            request.Referer = referer;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            request.AllowAutoRedirect = false;
            request.Timeout = request.ReadWriteTimeout = 4000;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), encoding))
                {
                    if (response.StatusCode != HttpStatusCode.OK) throw new IOException("行情源返回异常状态");
                    return reader.ReadToEnd();
                }
            }
            catch (WebException e)
            {
                if (e.Response != null) e.Response.Dispose();
                throw new IOException(e.Status == WebExceptionStatus.Timeout ? "行情请求超时" : "行情源连接失败", e);
            }
        }

        static double Number(object value)
        {
            double n;
            if (!Double.TryParse(Convert.ToString(value, Inv), NumberStyles.Float, Inv, out n)
                || Double.IsInfinity(n) || Double.IsNaN(n) || n < 0) return 0;
            return n;
        }

        // The provider's own update time can be later than the closing auction.
        // Never replace a missing timestamp with DateTime.Now.
        static Quote ParseQuote(string symbol, string[] f, bool sina)
        {
            if (f.Length < (sina ? 32 : 38) || (!sina && f[2] != symbol.Substring(2))) return null;
            DateTime time;
            string timestamp = sina ? f[30] + " " + f[31] : f[30];
            if (!DateTime.TryParseExact(timestamp, sina ? "yyyy-MM-dd HH:mm:ss" : "yyyyMMddHHmmss",
                Inv, DateTimeStyles.None, out time)) return null;
            string name = f[sina ? 0 : 1].Trim();
            double last = Number(f[3]), previous = Number(f[sina ? 2 : 4]);
            if (name.Length == 0 || (last <= 0 && previous <= 0)) return null;
            double amount, volume;
            if (sina)
            {
                // Sina's SH indices are in lots, SZ indices and ordinary securities in units.
                volume = Number(f[8]) / (symbol.StartsWith("sh000") ? 1 : 100);
                amount = Number(f[9]);
            }
            else
            {
                volume = Number(f[6]);
                // Field 35 has price/lots/yuan; 37 is rounded to ten thousand yuan.
                var trade = f[35].Split('/');
                amount = trade.Length == 3 ? Number(trade[2]) : Number(f[37]) * 10000;
            }
            return new Quote { Symbol = symbol, Name = name, Price = last, Previous = previous,
                Open = Number(f[sina ? 1 : 5]), High = Number(f[sina ? 4 : 33]),
                Low = Number(f[sina ? 5 : 34]), Time = time, Volume = volume, Amount = amount };
        }

        internal static Dictionary<string, Quote> ParseQuotes(string response, bool sina, string[] symbols)
        {
            var quotes = new Dictionary<string, Quote>();
            string prefix = sina ? "var hq_str_" : "v_";
            foreach (string raw in response.Split(';'))
            {
                string line = raw.Trim();
                int equals = line.IndexOf('=');
                if (!line.StartsWith(prefix, StringComparison.Ordinal) || equals != prefix.Length + 8) continue;
                string symbol = line.Substring(prefix.Length, 8);
                if (!symbols.Contains(symbol)) continue;
                var fields = line.Substring(equals + 1).Trim(' ', '"').Split(sina ? ',' : '~');
                Quote q = ParseQuote(symbol, fields, sina);
                if (q != null) quotes[symbol] = q;
            }
            return quotes;
        }

        internal static Dictionary<string, Quote> RequestQuotes(string[] symbols, bool sina)
        {
            string nonce = DateTime.UtcNow.Ticks.ToString(Inv);
            string url = sina ? "https://hq.sinajs.cn/rn=" + nonce + "&list="
                              : "https://qt.gtimg.cn/r=0." + nonce + "q=";
            string referer = sina ? "https://finance.sina.com.cn/" : "https://gu.qq.com/";
            return ParseQuotes(Get(url + String.Join(",", symbols), Gbk, referer), sina, symbols);
        }

        public static Dictionary<string, Quote> FetchQuotes(string[] symbols)
        {
            var result = new Dictionary<string, Quote>();
            string[] all = symbols.Select(RequiredSymbol).Distinct().ToArray();
            for (int start = 0; start < all.Length; start += 80)
            {
                string[] batch = all.Skip(start).Take(80).ToArray();
                try
                {
                    foreach (var pair in RequestQuotes(batch, false)) result[pair.Key] = pair.Value;
                }
                catch (IOException) { /* Retry via the other provider. */ }
                string[] missing = batch.Where(s => !result.ContainsKey(s)).ToArray();
                if (missing.Length == 0) continue;
                try
                {
                    foreach (var pair in RequestQuotes(missing, true)) result[pair.Key] = pair.Value;
                }
                catch (IOException e)
                {
                    if (result.Count == 0) throw new IOException("未能获取报价，请检查网络或稍后重试", e);
                }
            }
            if (all.Length != 0 && result.Count == 0) throw new IOException("暂无报价，请检查证券代码或稍后重试");
            return result;
        }

        static object Field(object value, string key)
        {
            var map = value as Dictionary<string, object>;
            object child;
            return map != null && map.TryGetValue(key, out child) ? child : null;
        }

        static object[] Items(object value)
        {
            return value as object[] ?? new object[0];
        }

        static object HistoryData(string json)
        {
            try
            {
                var root = new JavaScriptSerializer().DeserializeObject(json);
                return Field(root, "data");
            }
            catch (ArgumentException e) { throw new IOException("历史行情格式异常", e); }
            catch (InvalidOperationException e) { throw new IOException("历史行情格式异常", e); }
        }

        internal static List<Bar> ParseMinutes(string json, string symbol)
        {
            var days = Items(Field(Field(HistoryData(json), symbol), "data"));
            foreach (object day in days.OrderByDescending(d => Field(d, "date") as string))
            {
                string date = Field(day, "date") as string;
                if (String.IsNullOrEmpty(date)) continue;
                var points = new SortedDictionary<DateTime, Bar>();
                foreach (string line in Items(Field(day, "data")).OfType<string>())
                {
                    var f = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    DateTime t;
                    if (f.Length < 3 || !DateTime.TryParseExact(date + f[0], "yyyyMMddHHmm", Inv,
                        DateTimeStyles.None, out t)) continue;
                    int hhmm = t.Hour * 100 + t.Minute;
                    // Exclude after-hours fixed-price trading and any lunch break points.
                    if (hhmm < 930 || (hhmm > 1130 && hhmm < 1300) || hhmm > 1500) continue;
                    double price = Number(f[1]);
                    if (price <= 0) continue;
                    // Minute quotes are close samples, not full OHLC candles.
                    points[t] = new Bar { Time = t, Close = price, Open = price, High = price, Low = price,
                        Volume = Number(f[2]), Amount = f.Length > 3 ? Number(f[3]) : 0 };
                }
                if (points.Count == 0) continue;
                double volume = 0, amount = 0;
                foreach (var bar in points.Values)
                {
                    double v = bar.Volume, a = bar.Amount;
                    bar.Volume = Math.Max(0, v - volume);
                    bar.Amount = Math.Max(0, a - amount);
                    volume = Math.Max(v, volume);
                    amount = Math.Max(a, amount);
                }
                return points.Values.ToList();
            }
            throw new IOException("暂无分时数据");
        }

        internal static List<Bar> ParseDaily(string json, string symbol)
        {
            object data = Field(HistoryData(json), symbol);
            var rows = Items(Field(data, "qfqday"));
            if (rows.Length == 0) rows = Items(Field(data, "day")); // e.g. indices
            return DailyRows(rows.OfType<object[]>(), false);
        }

        internal static List<Bar> ParseEastDaily(string json, string symbol)
        {
            var data = HistoryData(json);
            if (Field(data, "code") as string != symbol.Substring(2)
                || Convert.ToString(Field(data, "market"), Inv) != (symbol.StartsWith("sh") ? "1" : "0"))
                throw new IOException("未收到对应证券的日线");
            var rows = Items(Field(data, "klines")).OfType<string>().Select(x => x.Split(','));
            return DailyRows(rows, true);
        }

        static List<Bar> DailyRows(IEnumerable<object[]> rows, bool hasAmount)
        {
            var result = new SortedDictionary<DateTime, Bar>();
            foreach (var f in rows)
            {
                DateTime time;
                if (f.Length < 6 || !DateTime.TryParseExact(f[0] as string, "yyyy-MM-dd", Inv,
                    DateTimeStyles.None, out time)) continue;
                var bar = new Bar { Time = time, Open = Number(f[1]), Close = Number(f[2]),
                    High = Number(f[3]), Low = Number(f[4]), Volume = Number(f[5]),
                    Amount = hasAmount && f.Length > 6 ? Number(f[6]) : 0 };
                if (bar.Low > 0 && bar.Low <= Math.Min(bar.Open, bar.Close)
                    && bar.High >= Math.Max(bar.Open, bar.Close)) result[time] = bar;
            }
            if (result.Count == 0) throw new IOException("暂无日线数据");
            return result.Values.ToList();
        }

        public static List<Bar> FetchMinutes(string symbol)
        {
            symbol = RequiredSymbol(symbol);
            string url = HistoryHost + "day/query?code=" + symbol + "&_=" + DateTime.UtcNow.Ticks.ToString(Inv);
            return ParseMinutes(Get(url, Encoding.UTF8), symbol);
        }

        static List<Bar> TencentDaily(string symbol)
        {
            string url = HistoryHost + "fqkline/get?param=" + symbol + ",day,,,200,qfq&_=" + DateTime.UtcNow.Ticks.ToString(Inv);
            return ParseDaily(Get(url, Encoding.UTF8), symbol);
        }

        internal static List<Bar> EastDaily(string symbol)
        {
            string id = (symbol.StartsWith("sh") ? "1." : "0.") + symbol.Substring(2);
            string url = "https://push2his.eastmoney.com/api/qt/stock/kline/get?secid=" + id
                + "&klt=101&fqt=1&lmt=200&end=20500101&fields1=f1,f2,f3,f4,f5,f6"
                + "&fields2=f51,f52,f53,f54,f55,f56,f57&_=" + DateTime.UtcNow.Ticks.ToString(Inv);
            return ParseEastDaily(Get(url, Encoding.UTF8, "https://quote.eastmoney.com/"), symbol);
        }

        public static List<Bar> FetchDaily(string symbol)
        {
            symbol = RequiredSymbol(symbol);
            // Tencent can return only the most recent day for a BSE ticker.
            bool beijing = symbol.StartsWith("bj");
            try { return beijing ? EastDaily(symbol) : TencentDaily(symbol); }
            catch (IOException) { return beijing ? TencentDaily(symbol) : EastDaily(symbol); }
        }
    }
}
