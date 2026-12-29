#if FEED_TEST
// Compile with /define:FEED_TEST, Models.cs and Data.cs only. No internet or user profile access.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace StockFloat
{
    internal static class Market
    {
        public static Func<string[], Dictionary<string, Quote>> Quotes;
        public static Func<string, List<Bar>> Minutes, Daily;
        public static string Normalize(string symbol) { return symbol; }
        public static Dictionary<string, Quote> FetchQuotes(string[] symbols) { return Quotes(symbols); }
        public static List<Bar> FetchMinutes(string symbol) { return Minutes(symbol); }
        public static List<Bar> FetchDaily(string symbol) { return Daily(symbol); }
    }

    internal sealed class ReplayContext : SynchronizationContext
    {
        readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();
        public override void Post(SendOrPostCallback callback, object state)
        {
            queue.Add(() => callback(state));
        }
        public void Finish(Func<bool> done)
        {
            while (!done())
            {
                Action action;
                if (!queue.TryTake(out action, 5000)) throw new TimeoutException("Feed did not complete");
                action();
            }
        }
    }

    internal static class FeedTests
    {
        const string Symbol = "sh603893";
        static readonly DateTime Day = new DateTime(2026, 12, 25);
        static int count;
        static void Expect(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            ++count;
        }
        static Quote Price(DateTime time, double p)
        {
            return new Quote { Symbol = Symbol, Name = "样例", Time = time, Price = p, Previous = 10,
                Open = 10, High = Math.Max(10, p), Low = Math.Min(10, p), Volume = 1000, Amount = 1000000 };
        }
        static Bar Point(DateTime time, double price)
        {
            return new Bar { Time = time, Open = price, High = price, Low = price, Close = price, Volume = 13, Amount = 13000 };
        }
        static void Clock()
        {
            var t = Day.AddHours(10);
            for (int interval = 1; interval <= 3; ++interval)
                Expect(Trading.Delay(t, interval) == interval, "Trading interval");
            Expect(Trading.Active(Day.AddMinutes(555)) && !Trading.Active(Day.AddMinutes(554)), "Opening auction");
            Expect(!Trading.Active(Day.AddHours(12)) && Trading.Active(Day.AddHours(13)), "Lunch");
            Expect(!Trading.Active(Day.AddMinutes(905)) && Trading.Delay(Day.AddMinutes(905), 2) > 3, "After close");
            Expect(!Trading.Active(t.AddDays(1)) && Trading.Delay(t.AddDays(1), 1) > 3, "Saturday");
            Expect(!Trading.Active(t.AddDays(2)), "Sunday");
            Expect(Trading.Stale(Price(t.AddSeconds(-31), 10), t), "Over 30 seconds old");
            Expect(!Trading.Stale(Price(t.AddSeconds(-3), 10), t), "Recent valid quote");
            Expect(Trading.Stale(Price(t.AddSeconds(70), 10), t), "Future clock");
            Expect(!Trading.Traded(null), "Missing quote");
            Expect(!Trading.Traded(Price(t, 0)), "Missing price");
            Expect(!Trading.Traded(new Quote {Time=t, Price=10}), "No trades");
            Expect(Trading.Status(Price(t, 10), t.AddDays(1)) != Trading.Status(Price(t, 10), t), "Weekend status");
        }
        static void Samples()
        {
            var t = Day.AddHours(10);
            var original = new List<Bar> { Point(t, 10), Point(t.AddMinutes(1), 10) };
            var bars = original;
            for (int second = 0, step = 0; second < 60; second += 1 + (step++ % 3))
            {
                double p = 10 + second / 100.0;
                bars = Trading.Series(bars, Price(t.AddSeconds(second), p), false);
                Expect(bars.Count == 2 && bars.Last().Close == p && bars.Last().Time == t.AddMinutes(1), "Intraminute replacement");
            }
            Expect(original.Last().Close == 10 && bars.Last().Volume == 13, "Preserve original and minute volume");
            var observed = new List<Bar> { Point(t.AddMinutes(35),215.60),Point(t.AddMinutes(36),215.92) };
            var revised=Trading.Series(observed, Price(t.AddMinutes(35).AddSeconds(26),216),false);
            Expect(revised.Count==2 && revised.Last().Close==216 && revised[0].Close==215.60,"Live 10:35 quote amends only the open 10:36 sample");
            Expect(Trading.Series(revised, Price(t.AddMinutes(36).AddSeconds(2),217),false).Last().Time==t.AddMinutes(37),"Next minute after replay");
            Expect(Trading.Series(new List<Bar>(),Price(Day.AddMinutes(570).AddSeconds(5),10),false).Last().Time==Day.AddMinutes(571),"Separate opening anchor");
            Expect(Trading.Series(new List<Bar>(),Price(Day.AddMinutes(780).AddSeconds(5),10),false).Last().Time==Day.AddMinutes(781),"Separate afternoon anchor");
            Expect(Trading.Series(new List<Bar>(),Price(Day.AddMinutes(690).AddSeconds(5),10),false).Last().Time==Day.AddMinutes(690),"Morning session capped at 11:30");
            Expect(Trading.Series(new List<Bar>(),Price(Day.AddMinutes(900).AddSeconds(5),10),false).Last().Time==Day.AddMinutes(900),"Close capped at 15:00");
            bars = Trading.Series(bars, Price(t.AddMinutes(1), 11), false);
            Expect(bars.Count == 3 && bars.Last().Close == 11, "Minute rollover");
            Expect(Trading.Series(bars, Price(t, 9), false).Last().Close == 11, "Old minute must not overwrite new");
            Expect(Trading.Series(bars, null, false).Count == 3, "No quote");
            Expect(Trading.Series(bars, Price(t.AddMinutes(2), 0), false).Count == 3, "Ignore zero value");
            var lunch = Trading.Series(bars, Price(Day.AddHours(12), 10), false);
            Expect(lunch.Last().Time <= Day.AddMinutes(690), "No lunchtime bar");
            var closed = Trading.Series(lunch, Price(Day.AddHours(16), 10), false);
            Expect(closed.Last().Time <= Day.AddMinutes(900), "No after-hours bar");
            var monday = Day.AddDays(3);
            Expect(Trading.Series(closed, Price(monday.AddMinutes(565), 12), false).Count == 0, "Do not show Friday in Monday pre-open");
            var paused = new Quote { Time = monday.AddHours(10), Price = 10 };
            Expect(Trading.Series(closed, paused, false).Count == 0, "Do not use prior minutes for a suspended stock");
            var next = Trading.Series(closed, Price(monday.AddMinutes(570), 12), false);
            Expect(next.Count == 1 && next[0].Time.Date == monday, "Do not join different intraday sessions");
            Expect(Trading.Series(next, Price(t, 11), false).Last().Time.Date == monday, "Ignore prior session");
            var daily = new List<Bar> { Point(Day.AddDays(-1), 10) };
            daily = Trading.Series(daily, Price(t, 11), true);
            var q = Price(t.AddSeconds(3), 9);
            q.High = 11;
            daily = Trading.Series(daily, q, true);
            var b = daily.Last();
            Expect(daily.Count == 2 && b.Time.Date == Day && b.Open == 10 && b.High == 11 && b.Low == 9
                && b.Close == 9 && b.Volume == q.Volume && b.Amount == q.Amount, "Single provisional daily OHLCV");
            Expect(Trading.Series(daily, Price(monday.AddHours(10), 12), true).Count == 3, "Daily rollover");
            b.Volume = 1200;
            Expect(Trading.Series(daily, Price(t,11),true).Last().Close==9, "Cached quote cannot rewind newer daily history");
            Expect(Trading.Consecutive(Day.AddMinutes(690),Day.AddMinutes(780)), "Lunch boundary");
            Expect(Trading.Consecutive(Day.AddMinutes(690),Day.AddMinutes(781)), "Lunch without a 13:00 sample");
            Expect(!Trading.Consecutive(Day.AddMinutes(690),Day.AddMinutes(790)), "Afternoon missing samples");
            var gap = new Ticker(Symbol);
            gap.Update(Price(t,10));
            gap.Update(Price(t.AddMinutes(1),11));
            gap.NextMinutes=DateTime.MaxValue;
            gap.Update(Price(t.AddMinutes(5),12));
            Expect(gap.NextMinutes==DateTime.MinValue && gap.Bars(false).Count==1, "Resume after hidden minutes triggers backfill and restarts indicators");
            gap.Cache.Minutes.InsertRange(2, new[]{Point(t.AddMinutes(3),10),Point(t.AddMinutes(4),11),Point(t.AddMinutes(5),12)});
            Expect(gap.Bars(false).Count==6, "After fill all samples are included again");
        }
        static void Cache()
        {
            Directory.CreateDirectory(LocalStore.Folder);
            File.WriteAllText(Path.Combine(LocalStore.Folder,"preferences.xml"),"<Preferences><Alpha>18</Alpha><MiniCount>3</MiniCount></Preferences>");
            var legacy = LocalStore.Load<Preferences>("preferences");
            legacy.Check();
            Expect(legacy.ContentAlpha==100 && legacy.Alpha==18 && legacy.MiniCount==3,"Existing settings retain fully opaque content");
            Expect(!legacy.HoverOnly && !new Preferences().HoverOnly, "Existing and new settings default to always visible");
            Expect(!legacy.OpeningReminder && legacy.LastOpeningDate==0,"Existing settings default to no opening alert");
            var options = new Preferences { Mode = "RSI", Interval = 3, Alpha = 0, ContentAlpha = 37, GreenUp = true, HoverOnly = true, Selected = Symbol,
                Symbols = new[] { Symbol }, Mini = true, OpeningReminder = true, LastOpeningDate = 20261229 };
            Expect(LocalStore.Save("preferences", options), "Store settings");
            options.Interval = 1;
            Expect(LocalStore.Save("preferences", options), "Replace settings");
            var copy = LocalStore.Load<Preferences>("preferences");
            copy.Check();
            Expect(copy.GreenUp && !new Preferences().GreenUp,"Remember inverted palette and default red up");
            Expect(copy.Alpha == 0 && copy.Interval == 1 && copy.Mode == "RSI" && copy.Mini && copy.Selected == Symbol, "Settings roundtrip");
            Expect(copy.ContentAlpha == 37, "Independent content opacity saved");
            Expect(copy.HoverOnly, "Remember hover-only display");
            Expect(copy.OpeningReminder && copy.LastOpeningDate==20261229,"Remember reminder and trading date");
            copy.ContentAlpha = 105;
            copy.Check();
            Expect(copy.ContentAlpha == 100 && copy.Alpha == 0, "Upper content opacity limit");
            copy.Alpha = 105;
            copy.ContentAlpha = -1;
            copy.Interval = 0;
            copy.Mode = "UNKNOWN";
            copy.Selected = "sz000001";
            copy.Symbols = new[] { Symbol, Symbol, "" };
            copy.Check();
            Expect(copy.Alpha == 100 && copy.Interval == 1 && copy.Mode == "MA" && copy.Symbols.Length == 1
                && copy.Selected == Symbol, "Normalize invalid settings");
            Expect(copy.ContentAlpha == 0, "Lower content opacity limit");
            copy.Symbols = new string[0];
            copy.Check();
            Expect(copy.Selected == null && new Feed(copy).Current == null, "Empty watchlist");
            var item = new Ticker(Symbol);
            var time = Day.AddHours(10);
            item.Update(Price(time, 11));
            item.Update(Price(time.AddSeconds(-1), 8));
            Expect(item.Last.Time == time && item.Last.Price == 11 && !string.IsNullOrEmpty(item.Error), "Older quote rejected");
            item.Update(Price(time.AddSeconds(2), 12));
            Expect(item.Cache.Minutes.Count == 1 && item.Error == null, "Fresh quote clears error");
            item.Cache.Daily = new List<Bar> { Point(Day.AddDays(-1), 9) };
            item.Persist(true);
            var saved = new Ticker(Symbol);
            Expect(saved.Last.Price == 12 && saved.Last.Name == "样例" && saved.Last.Time == time.AddSeconds(2), "Quote roundtrip");
            Expect(saved.Cache.Minutes.Count == 1 && saved.Bars(true).Count == 2 && !saved.Received, "Cache is not a fresh quote");
            saved.Update(Price(Day.AddHours(15), 12.5));
            saved.NextMinutes = saved.NextDaily = DateTime.MaxValue;
            saved.Update(Price(Day.AddDays(3).AddMinutes(565), 13));
            Expect(saved.Cache.Minutes.Count == 0 && saved.Bars(false).Count == 0, "Clear minutes at new trading day");
            Expect(saved.Bars(true).Count == 2 && saved.Bars(true).Last().Close == 12.5, "Preserve previous close during next auction");
            Expect(saved.NextDaily == DateTime.MinValue && saved.NextMinutes == DateTime.MinValue, "Reload history on date transition");
            saved.Update(Price(Day.AddDays(3).AddMinutes(570), 13));
            Expect(saved.Bars(true).Count == 3 && saved.Bars(true).Last().Close == 13, "New day after auction");
            Expect(saved.Bars(false).Count == 1 && saved.Bars(false).Last().Close == 13, "New session starts with fresh bar");
            item.Update(Price(Day.AddDays(3).AddMinutes(565), 13));
            Expect(item.Cache.Daily.Count == 1, "A prior intraday quote cannot become a final close");
            File.WriteAllText(Path.Combine(LocalStore.Folder, Symbol + ".xml"), "truncated");
            Expect(new Ticker(Symbol).Last == null, "Corrupt snapshot recovery");
            LocalStore.Forget(Symbol);
        }
        static void Lifecycle(ReplayContext ctx)
        {
            var options = new Preferences { Symbols = new[] { Symbol }, Selected = Symbol };
            var feed = new Feed(options);
            var ticker = feed.Current;
            int calls = 0, updates = 0;
            var time = Day.AddHours(10);
            var workerThread = Thread.CurrentThread.ManagedThreadId;
            Market.Quotes = symbols =>
            {
                Interlocked.Increment(ref calls);
                return new Dictionary<string, Quote> { { Symbol, Price(time, 11) } };
            };
            Market.Minutes = symbol => new List<Bar> { Point(time, 10) };
            Market.Daily = symbol => new List<Bar> { Point(Day.AddDays(-1), 9) };
            feed.Changed = () => { Expect(workerThread == Thread.CurrentThread.ManagedThreadId, "Callbacks return to dispatcher"); updates++; };
            feed.Refresh(true);
            Expect(!feed.Busy && !ticker.HistoryBusy && calls == 0, "No hidden polling");
            feed.Enabled = true;
            feed.Tick();
            feed.Tick();
            ctx.Finish(() => !feed.Busy && !ticker.HistoryBusy);
            feed.Tick();
            ctx.Finish(() => !ticker.HistoryBusy);
            Expect(calls == 1 && updates == 3 && ticker.GotDaily && ticker.GotMinutes && ticker.Cache.Minutes.Count == 2 && ticker.Last.Price == 11, "Coalesced requests / minute and daily history");
            Market.Quotes = symbols => { throw new IOException("offline"); };
            Market.Minutes = symbol => { throw new IOException("offline"); };
            feed.Refresh(true);
            ctx.Finish(() => !feed.Busy && !ticker.HistoryBusy);
            Expect(ticker.Last.Price == 11 && ticker.Cache.Minutes.Count == 2 && ticker.Error != null
                && ticker.MinuteError != null && feed.Due > DateTime.UtcNow, "Failure preserves data and backs off");
            Market.Quotes = symbols => new Dictionary<string, Quote>();
            feed.Refresh(false);
            ctx.Finish(() => !feed.Busy && !ticker.HistoryBusy);
            Expect(ticker.Last.Price == 11 && ticker.Error != null, "Missing symbol warning");
            options.Daily = true;
            Market.Quotes = symbols => new Dictionary<string, Quote> { { Symbol, Price(time.AddSeconds(2), 12) } };
            feed.Refresh(true);
            ctx.Finish(() => !feed.Busy && !ticker.HistoryBusy);
            Expect(ticker.Error == null && ticker.Bars(true).Last().Close == 12 && ticker.Bars(true).Count == 2, "Recovered daily view");
        }
        static void ManyCharts(ReplayContext ctx)
        {
            var symbols = Enumerable.Range(1,10).Select(i=>"sh"+(600000+i)).ToArray();
            var options=new Preferences { Symbols=symbols, Selected=symbols[8], Mini=true, MiniCount=25 };
            options.Check();
            Expect(options.MiniRows==8 && options.VisibleSymbols().SequenceEqual(symbols.Skip(8).Concat(symbols.Take(6))),"eight rows wrap in watchlist order");
            var feed=new Feed(options);
            var time=Day.AddHours(11);
            Market.Quotes = codes=>codes.ToDictionary(s=>s,s=>{
                var q=Price(time,10+Array.IndexOf(symbols,s)); q.Symbol=s; return q;
            });
            int minuteCalls=0, dayCalls=0;
            Market.Minutes=s=>{
                Interlocked.Increment(ref minuteCalls);
                return new List<Bar> {Point(time,9+Array.IndexOf(symbols,s))};
            };
            Market.Daily=s=>{
                Interlocked.Increment(ref dayCalls);
                return new List<Bar> {Point(Day.AddDays(-1),8+Array.IndexOf(symbols,s))};
            };
            feed.Enabled=true;
            for (int cycle=0;cycle<8;cycle++)
            {
                feed.Tick();
                Expect(feed.Stocks.Values.Count(x=>x.HistoryBusy)<=3,"History concurrency cap");
                ctx.Finish(()=>!feed.Busy && feed.Stocks.Values.All(t=>!t.HistoryBusy));
            }
            Expect(minuteCalls==8 && dayCalls==8,"Fetch only visible time series once");
            foreach (var id in options.VisibleSymbols())
            {
                var item=feed.Stocks[id];
                Expect(item.GotDaily && item.GotMinutes && item.Bars(false).Last().Close==10+Array.IndexOf(symbols,id)
                    && item.Bars(false).First().Close==9+Array.IndexOf(symbols,id),"Separate history "+id);
            }
            options.Selected=symbols[9];
            for(int i=0;i<2;i++)
            {
                feed.Tick();
                ctx.Finish(()=>!feed.Busy && feed.Stocks.Values.All(t=>!t.HistoryBusy));
            }
            Expect(minuteCalls==9 && dayCalls==9 && feed.Stocks[symbols[6]].GotDaily,"Scroll loads only newly visible symbol");
            options.MiniCount=0;
            options.Check();
            Expect(options.MiniRows==1,"Minimum one row");
            foreach(var id in symbols) LocalStore.Forget(id);
        }
        static int Main()
        {
            LocalStore.Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "feed-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var ctx = new ReplayContext();
                SynchronizationContext.SetSynchronizationContext(ctx);
                Clock();
                Samples();
                Cache();
                Lifecycle(ctx);
                ManyCharts(ctx);
                Console.WriteLine("Feed replay passed ({0} assertions).", count);
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
            finally
            {
                if (Directory.Exists(LocalStore.Folder))
                {
                    foreach (var name in new[] { "preferences.xml", Symbol + ".xml" })
                        File.Delete(Path.Combine(LocalStore.Folder, name));
                    foreach(int i in Enumerable.Range(1,10)) LocalStore.Forget("sh"+(600000+i));
                    Directory.Delete(LocalStore.Folder, false);
                }
            }
        }
    }
}
#endif
