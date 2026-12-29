using System;
using System.Linq;
using System.Windows;

namespace StockFloat
{
    // Synthetic quotes for deterministic, network-free UI tests. Not linked into the app.
    internal sealed partial class Desk
    {
        void SeedMarket()
        {
            Trading.TestNow=new DateTime(2026,6,18,10,47,23);
            var now=Trading.Now;
            var random=new Random(205);
            var level=new[]{3650.0,11500,2460,4180};
            var change=new[]{.0092,-.0043,.0138,.0031};
            int row=0;
            foreach (var code in opt.Symbols)
            {
                var item=feed.Stocks[code];
                item.Cache=new Snapshot();
                double previous=level[row], price=previous*(1+change[row]);
                var day=now.Date;
                double close=previous;
                for(int i=0;i<90;i++)
                {
                    do { day=day.AddDays(-1); } while(!Trading.Weekday(day));
                    double open=close*(.998+.014*(random.NextDouble()-.5));
                    item.Cache.Daily.Insert(0,new Bar {Time=day,Open=open,Close=close,
                        High=Math.Max(open,close)*1.004,Low=Math.Min(open,close)*.996,Volume=80000});
                    close=open;
                }
                double noise=0;
                for(int i=0;i<78;i++)
                {
                    double f=i/78.0;
                    noise=noise*.87+(random.NextDouble()-.5)*.0022;
                    double wave=.0015*Math.Sin(13*f+row)+.00085*Math.Cos(28*f-2*row);
                    double p=previous*(1+f*change[row]+(wave+noise)*(1-f*f));
                    item.Cache.Minutes.Add(new Bar {Time=now.Date.AddMinutes(570+i),Open=p,High=p,Low=p,Close=p,Volume=120});
                }
                item.Update(new Quote {Symbol=code,Name=catalog.Items[code].Name,Price=price,Previous=previous,
                    Open=item.Cache.Minutes[0].Open,Time=now,Volume=52000,
                    High=Math.Max(price,item.Cache.Minutes.Max(b=>b.Close)),Low=Math.Min(price,item.Cache.Minutes.Min(b=>b.Close))});
                item.GotDaily=item.GotMinutes=true;
                row++;
            }
        }
        void OfflinePreview()
        {
            SeedMarket();
            Image("home");
            Assert(!opt.ShowSignals && FindHit(new Point(205,341)).Run==null,"signals opt in");
            Page("settings");
            Image("preferences");
            ClickAt(75,400);
            ClickAt(285,400);
            Assert(opt.Numbered && opt.ShowSignals,"independent numbered and signal settings");
            opt.Mini=true;
            opt.MiniCount=3;
            Page("home");
            Image("numbered");
            var first=FindHit(new Point(48,46)).Help;
            Assert(first.StartsWith("01") && !first.Contains(NameOf(feed.Current)) && !first.Contains(feed.Current.Code)
                && !first.Contains("加仓") && !first.Contains("卖出") && !first.Contains(Price(feed.Current.Last)),"numbered tooltip");
            Step(1);
            Image("shifted");
            Assert(FindHit(new Point(48,46)).Help.StartsWith("02"),"watchlist index survives rolling");
            feed.Current.Error="模拟断网";
            Image("numbered-cache");
            Assert(FindHit(new Point(48,46)).Help.Contains("缓存"),"warn on stale data");
            feed.Current.Error=null;
            Step(-1);
            opt.MiniCount=1;
            ResizeDesk();
            Image("numbered-one");
            Assert(FindHit(new Point(45,24)).Help==first,"same first symbol in single-row mode");
            opt.ShowSignals=opt.Numbered=false;
            opt.MiniCount=3;
            ResizeDesk();
            Image("compact");
            Assert(FindHit(new Point(48,46)).Help.Contains(NameOf(feed.Current)),"standard tooltip");
            opt.MiniCount=1;
            ResizeDesk();
            Image("compact-one");
            ToggleMini();
            OffScreen(false);
        }
    }
}
