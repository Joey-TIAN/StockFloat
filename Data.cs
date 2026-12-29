using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Serialization;

namespace StockFloat
{
    public class Preferences
    {
        public string[] Symbols;
        public string Selected;
        public const int DefaultAlpha = 92, DefaultContentAlpha = 100;
        public int Interval = 2, Alpha = DefaultAlpha, ContentAlpha = DefaultContentAlpha, Hotkey = 0, MiniCount = 1;
        public bool Pin = true, Light, Mini, Daily, GreenUp, HoverOnly;
        public bool OpeningReminder, Numbered, ShowSignals;
        public bool ShowPrice=true, ShowPercent=true, ShowCode=true, ShowLine=true;
        public string LineColor="auto";
        public static bool ValidColor(string value)
        {
            return value=="auto" || (value!=null && System.Text.RegularExpressions.Regex.IsMatch(value,@"\A#[0-9a-fA-F]{6}\z"));
        }
        public int LastOpeningDate;
        public double Left = double.NaN, Top = double.NaN;
        public string Mode = "MA";
        public static readonly string[] Modes = { "MA", "MACD", "RSI", "BOLL", "KDJ" };
        public static readonly string[] Keys = { "Ctrl+Alt+Q", "Alt+Q", "F8", "关闭" };
        public static readonly string[] Examples = { "sh000001", "sz399001", "sz399006", "sh000300" };
        public const int Capacity = 40;
        public const int MaxMini = 8;
        public int MiniRows { get { return Math.Min(MiniCount, Symbols.Length); } }
        public string[] VisibleSymbols()
        {
            if (Selected == null || Symbols.Length==0) return new string[0];
            if (!Mini || MiniRows==1) return new[]{Selected};
            int start=Math.Max(0,Array.IndexOf(Symbols,Selected));
            var result=new string[MiniRows];
            for(int i=0;i<result.Length;i++) result[i]=Symbols[(start+i)%Symbols.Length];
            return result;
        }

        public void Check()
        {
            Symbols = (Symbols ?? Examples).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(Market.Normalize).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(Capacity).ToArray();
            if (!Symbols.Contains(Selected)) Selected = Symbols.FirstOrDefault();
            if (!Modes.Contains(Mode)) Mode = "MA";
            if (Hotkey < 0 || Hotkey >= Keys.Length) Hotkey = 0;
            Interval = Math.Max(1, Math.Min(3, Interval));
            Alpha = Math.Max(0, Math.Min(100, Alpha));
            ContentAlpha = Math.Max(0, Math.Min(100, ContentAlpha));
            MiniCount = Math.Max(1, Math.Min(MaxMini, MiniCount));
            if (!ValidColor(LineColor)) LineColor="auto";
        }
    }

    public class Snapshot
    {
        public Quote Last;
        public List<Bar> Daily = new List<Bar>(), Minutes = new List<Bar>();
    }

    internal static class LocalStore
    {
        public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StockFloat");
        public static T Load<T>(string name) where T : class, new()
        {
            try { return Read<T>(name); }
            catch { return new T(); }
        }
        // A profile patch must fail on unreadable data instead of replacing it with defaults.
        public static T Read<T>(string name,string directory=null) where T : class, new()
        {
            using (var reader = XmlReader.Create(Path.Combine(directory ?? Folder, name + ".xml"),
                new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 3000000 }))
                return (T)new XmlSerializer(typeof(T)).Deserialize(reader);
        }
        public static bool Save<T>(string name, T model)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, name + ".xml");
                using (var stream = File.Create(path + ".new")) new XmlSerializer(typeof(T)).Serialize(stream, model);
                if (File.Exists(path)) File.Replace(path + ".new", path, null);
                else File.Move(path + ".new", path);
                return true;
            }
            catch { return false; }
        }
        public static void Forget(string symbol)
        {
            if (string.IsNullOrEmpty(symbol) || Market.Normalize(symbol) != symbol) return;
            try { File.Delete(Path.Combine(Folder, symbol + ".xml")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    internal static class Trading
    {
#if VISUAL_TEST
        public static DateTime? TestNow;
        public static DateTime Now { get { return TestNow ?? DateTime.UtcNow.AddHours(8); } }
#else
        public static DateTime Now { get { return DateTime.UtcNow.AddHours(8); } }
#endif
        public static int Minute(DateTime t) { return t.Hour * 60 + t.Minute; }
        public static bool Consecutive(DateTime a, DateTime b)
        {
            if (a.Date != b.Date) return false;
            int x = Minute(a), y = Minute(b);
            return y == x + 1 || (x == 690 && (y == 780 || y == 781));
        }
        public static bool Weekday(DateTime t) { return t.DayOfWeek != DayOfWeek.Saturday && t.DayOfWeek != DayOfWeek.Sunday; }
        public static bool Active(DateTime t)
        {
            int m = Minute(t);
            return Weekday(t) && ((m >= 555 && m <= 690) || (m >= 780 && m <= 900));
        }
        public static int Delay(DateTime t, int interval)
        {
            int m = Minute(t);
            if (Active(t)) return interval;
            if (Weekday(t) && m > 900 && m <= 930) return 15;
            return 60;
        }
        public static bool Traded(Quote q)
        {
            return q != null && q.Time != DateTime.MinValue && q.Price > 0 && (q.Open > 0 || q.Volume > 0);
        }
        public static bool Stale(Quote q, DateTime now)
        {
            if (q == null || !Active(now)) return false;
            var age = (now - q.Time).TotalSeconds;
            return age > 30 || age < -60;
        }
        public static string Status(Quote q, DateTime t)
        {
            if (q == null) return "等待报价";
            if (!Traded(q)) return "暂无成交";
            if (Stale(q,t)) return "旧报价";
            if (Active(t)) return "盘中";
            int m = Minute(t);
            if (Weekday(t) && m > 690 && m < 780 && q.Time.Date == t.Date) return "午休";
            if (Weekday(t) && m > 900 && m <= 930 && q.Time.Date == t.Date) return "盘后";
            return "休市";
        }

        // Quote snapshots amend a single, still-changing period. They never
        // become one technical-analysis observation per network request.
        public static List<Bar> Series(IList<Bar> history, Quote q, bool daily)
        {
            var result = new List<Bar>(history);
            if (!daily && q != null && q.Time != DateTime.MinValue && result.Count > 0 && result.Last().Time.Date < q.Time.Date)
                result.Clear();
            if (!Traded(q)) return result;
            var day = q.Time.Date;
            int m = Minute(q.Time);
            if (m < 570) return result;
            // The minute feed labels an in-progress sample by its ending time.
            // 10:35:23 and 10:35:47 both update 10:36. The 09:30 and 13:00
            // anchors belong to the provider and should not be overwritten.
            if (m < 690) m++;
            else if (m < 780) m = 690;
            else if (m < 900) m++;
            else m = 900;
            var time = daily ? day : day.AddMinutes(m);
            var last = result.LastOrDefault();
            if (last != null && last.Time.Date > day) return result;
            if (!daily && last != null && last.Time > time) return result;
            bool replace = last != null && (daily ? last.Time.Date == day : last.Time == time);
            // History can arrive before a poll recovers. A cached morning quote
            // cannot replace a daily candle with a higher cumulative volume.
            if (daily && replace && last.Volume > q.Volume+1) return result;
            var b = new Bar { Time = time, Open = q.Price, High = q.Price, Low = q.Price, Close = q.Price };
            if (daily)
            {
                if (q.Open > 0) b.Open = q.Open;
                b.High = Math.Max(Math.Max(q.High, b.Open), b.Close);
                b.Low = Math.Min(Math.Min(q.Low > 0 ? q.Low : q.Price, b.Open), b.Close);
                b.Volume = q.Volume;
                b.Amount = q.Amount;
            }
            else if (replace)
            {
                b.Volume = last.Volume;
                b.Amount = last.Amount;
            }
            if (replace) result[result.Count-1] = b;
            else result.Add(b);
            return result;
        }
    }

    internal sealed class Ticker
    {
        public readonly string Code;
        public Snapshot Cache;
        public bool Received, HistoryBusy, GotDaily, GotMinutes;
        public string Error, MinuteError, DailyError;
        public DateTime NextMinutes, NextDaily, LastWrite;
        public Quote Last { get { return Cache.Last; } }
        public Ticker(string code)
        {
            Code = code;
            Cache = LocalStore.Load<Snapshot>(code);
            if (Cache.Last != null && Cache.Last.Symbol != code) Cache.Last = null;
            Cache.Minutes = Clean(Cache.Minutes);
            Cache.Daily = Clean(Cache.Daily);
        }
        static List<Bar> Clean(List<Bar> list)
        {
            return (list ?? new List<Bar>()).Where(x => x != null && x.Close > 0 && x.Time.Year > 1990)
                .OrderBy(x => x.Time).ToList();
        }
        public List<Bar> Bars(bool daily)
        {
            var series = Trading.Series(daily ? Cache.Daily : Cache.Minutes, Last, daily);
            if (!daily)
            {
                // Only use consecutive samples after a disconnection. The original
                // series stays in Cache until provider history fills the gap.
                for (int i=series.Count-1; i>0; --i)
                {
                    if (Trading.Consecutive(series[i-1].Time,series[i].Time)) continue;
                    series.RemoveRange(0,i);
                    break;
                }
            }
            return series;
        }
        public void Update(Quote q)
        {
            if (Last != null && Last.Time > q.Time) { Error = "收到更早的报价，已保留上一笔"; return; }
            if (Last != null && Last.Time.Date < q.Time.Date)
            {
                if (Trading.Minute(Last.Time) >= 900)
                    Cache.Daily = Trading.Series(Cache.Daily, Last, true);
                Cache.Minutes.Clear();
                GotMinutes = GotDaily = false;
                NextMinutes = NextDaily = DateTime.MinValue;
            }
            Cache.Last = q;
            Received = true;
            Error = null;
            if (Trading.Traded(q))
            {
                int count = Cache.Minutes.Count;
                Cache.Minutes = Trading.Series(Cache.Minutes, q, false);
                if (count > 0 && Cache.Minutes.Count > count &&
                    !Trading.Consecutive(Cache.Minutes[count-1].Time,Cache.Minutes[count].Time))
                    NextMinutes = DateTime.MinValue;
            }
        }
        public void Persist(bool force)
        {
            if (!force && (DateTime.UtcNow - LastWrite).TotalSeconds < 90) return;
            if (Last == null && Cache.Minutes.Count == 0 && Cache.Daily.Count == 0) return;
            LocalStore.Save(Code, Cache);
            LastWrite = DateTime.UtcNow;
        }
    }

    // All data mutations are on the dispatcher. Fetching is done on workers.
    internal sealed class Feed
    {
        public readonly Preferences Options;
        public readonly Dictionary<string,Ticker> Stocks = new Dictionary<string,Ticker>();
        public bool Enabled, Busy;
        public DateTime Due;
        public Action Changed;
        int failures, inFlight;
        bool active;
        public Feed(Preferences options)
        {
            Options = options;
            foreach (var code in options.Symbols) Stocks.Add(code, new Ticker(code));
        }
        public Ticker Current
        {
            get { return Options.Selected == null ? null : Stocks[Options.Selected]; }
        }
        public void Refresh(bool history)
        {
            Due = DateTime.MinValue;
            if (history) ResetHistory();
            Tick();
        }
        void ResetHistory()
        {
            foreach(var code in Options.VisibleSymbols())
            {
                var t=Stocks[code];
                t.NextMinutes=t.NextDaily=DateTime.MinValue;
                t.GotDaily=t.GotMinutes=false;
            }
        }
        public void Tick()
        {
            if (!Enabled || Current == null) return;
            bool currentSession = Trading.Active(Trading.Now);
            if (currentSession && !active) { Due=DateTime.MinValue; ResetHistory(); }
            active = currentSession;
            if (!Busy && DateTime.UtcNow >= Due) Poll();
            // Show every visible chart first. Minute views also need daily context for position signals.
            string[] visible=Options.VisibleSymbols();
            Schedule(visible,Options.Daily);
            if(!Options.Daily) Schedule(visible,true);
        }
        void Schedule(string[] symbols,bool daily)
        {
            foreach (var code in symbols)
            {
                if(inFlight>=3) break;
                var t=Stocks[code];
                if (!t.HistoryBusy && DateTime.UtcNow >= (daily ? t.NextDaily : t.NextMinutes))
                    History(t, daily);
            }
        }
        async void Poll()
        {
            Busy = true;
            var symbols = Options.Symbols;
            var started = DateTime.UtcNow;
            Due = started.AddSeconds(Trading.Delay(Trading.Now, Options.Interval));
            try
            {
                var data = await Task.Run(() => Market.FetchQuotes(symbols));
                foreach (var code in symbols)
                {
                    Ticker t; Quote q;
                    if (!Stocks.TryGetValue(code, out t)) continue;
                    if (data.TryGetValue(code, out q))
                    {
                        t.Update(q);
                        t.Persist(false);
                    }
                    else t.Error = "未收到报价，请核对股票代码";
                }
                failures = 0;
            }
            catch (Exception ex)
            {
                foreach (var code in symbols)
                    if (Stocks.ContainsKey(code)) Stocks[code].Error = ex.Message;
                failures = Math.Min(failures + 1, 5);
                if (Due > started) Due = DateTime.UtcNow.AddSeconds(Math.Min(60, 1 << failures));
            }
            finally { Busy = false; if (Changed != null) Changed(); }
        }
        async void History(Ticker t, bool daily)
        {
            t.HistoryBusy = true;
            inFlight++;
            try
            {
                var data = await Task.Run(() => daily ? Market.FetchDaily(t.Code) : Market.FetchMinutes(t.Code));
                if (!Stocks.ContainsKey(t.Code) || Stocks[t.Code] != t) return;
                if (data == null || data.Count == 0) throw new Exception("没有可用的历史数据");
                var previous = daily ? t.Cache.Daily : t.Cache.Minutes;
                if (previous.Count > 0 && data.Last().Time.Date < previous.Last().Time.Date)
                    throw new Exception("返回的行情早于已有记录");
                if (daily)
                {
                    t.Cache.Daily = data;
                    t.GotDaily = true;
                    t.DailyError = null;
                    t.NextDaily = DateTime.UtcNow.AddMinutes(Trading.Active(Trading.Now) ? 3 : 10);
                }
                else
                {
                    // Keep newly sampled minutes while a delayed history response catches up.
                    var end = data.Last().Time;
                    data.AddRange(previous.Where(x => x.Time.Date == end.Date && x.Time > end));
                    t.Cache.Minutes = Trading.Series(data, t.Last, false);
                    t.GotMinutes = true;
                    t.MinuteError = null;
                    t.NextMinutes = DateTime.UtcNow.AddSeconds(Trading.Active(Trading.Now) ? 35 : 180);
                }
                t.Persist(true);
            }
            catch (Exception ex)
            {
                var retry = DateTime.UtcNow.AddSeconds(30);
                if (daily) { t.DailyError = ex.Message; t.NextDaily = retry; }
                else { t.MinuteError = ex.Message; t.NextMinutes = retry; }
            }
            finally { t.HistoryBusy = false; inFlight--; if (Changed != null) Changed(); }
        }
    }
}
