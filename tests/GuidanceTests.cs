using System;
using System.Collections.Generic;
using System.Globalization;

namespace StockFloat
{
    internal static class GuidanceTests
    {
        static int tests;
        static readonly string[] Modes = {"MA","MACD","RSI","BOLL","KDJ"};
        static void Check(bool condition,string message)
        {
            if (!condition) { Console.Error.WriteLine("Failed: " + message); Environment.Exit(1); }
            tests++;
        }

        static List<Bar> Series(int count,Func<int,double> value)
        {
            var list=new List<Bar>();
            for(int i=0;i<count;++i)
            {
                double v=value(i);
                list.Add(new Bar { Time=new DateTime(2026,1,1).AddDays(i), Open=v, High=v, Low=v, Close=v });
            }
            return list;
        }

        static Guidance Run(IList<Bar> bars,string mode,bool daily=true)
        {
            var g=Guidance.Evaluate(bars,mode,daily);
            Check(!string.IsNullOrEmpty(g.Title) && g.Reason.Length<=19 && g.Detail.Contains(mode),"Copy "+g.Title+" "+g.Reason);
            if(!daily) Check(g.Tone==0 && !g.Strong,"Intraday position change");
            return g;
        }

        static bool Add(Guidance g) { return g.Tone>0; }
        static double Wave(int i) { return 100+.04*i+Math.Sin(i*2*Math.PI/13); }

        public static void Main()
        {
            System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
            var partial=Series(34,Wave);
            var flat=Series(60,i=>90);
            var falling=Series(60,i=>90-.5*i);
            var hot=Series(60,i=>90+.5*i);
            var spike=Series(73,i=>i==72 ? 108 : 100+Math.Sin(i));
            var crash=Series(73,i=>i==72 ? 91 : 100+Math.Sin(i));
            var choppy=Series(73,i=>i%2==0 ? 99 : 101);
            var bullish=Series(95,Wave);
            var early=Series(94,Wave);
            var invalid=Series(95,Wave);
            invalid[88].Close=double.NaN;
            foreach(var m in Modes)
            {
                Check(Run(null,m).Title=="等待确认","Missing data");
                Check(Run(partial,m).Title=="等待确认","Warm up");
                Check(Run(invalid,m).Title=="等待确认","Do not bridge an invalid price");
                Check(Run(flat,m).Title=="等待确认","Flat");
                Check(!Add(Run(choppy,m)),"Sideways");
                Check(Run(hot,m).Title=="暂缓加仓","Hot trend");
                Check(Run(spike,m).Title=="暂缓加仓","Do not chase");
                Check(!Add(Run(crash,m)),"Do not catch a crash");
                Check(!Add(Run(falling,m)),"Do not treat oversold as bullish");
                Run(bullish,m,false);
                Run(falling,m,false);
            }
            var d=Run(bullish,"MA");
            var p=Run(bullish,"MA",false);
            var w=Run(falling,"MA");
            var q=Run(falling,"MA",false);
            Check(d.Title=="强烈建议买入" && d.Tone==1 && d.Strong,"Confirmed daily setup " + d.Title);
            Check(Run(early,"MA").Title=="建议加仓","Early setup waits for confirmation");
            Check(p.Title=="继续持有","Only monitor on minute data");
            Check(w.Title=="建议卖出" && w.Tone==-1 && !w.Strong,"Sustained weakness");
            Check(Guidance.Combine(p,d).Title=="强烈建议买入","Close + minute confirmation");
            Check(Guidance.Combine(q,w).Title=="建议卖出","Double negative");
            var bearish=Series(95,i=>200-Wave(i));
            var sell=Run(bearish,"MA");
            Check(sell.Tone<0 && sell.Strong && sell.Title=="强烈建议卖出","Falling trend and growing negative MACD bars");
            Check(Guidance.Combine(q,sell).Strong && Guidance.Combine(q,sell).Tone==-1,"Bearish confirmation");
            Check(!Guidance.Combine(p,sell).Strong && Guidance.Combine(p,sell).Tone==0,"Conflict must never show strong sell");
            var intrabuy=Guidance.Evaluate(bullish,"MA",true,false);
            var intrasell=Guidance.Evaluate(bearish,"MA",true,false);
            Check(intrabuy.Tone==1 && !intrabuy.Strong && intrabuy.Title=="建议加仓","Open daily buy not strong");
            Check(intrasell.Tone==-1 && !intrasell.Strong && intrasell.Title=="建议卖出","Open daily sell not strong");
            Check(!Guidance.Combine(p,intrabuy).Strong && !Guidance.Combine(q,intrasell).Strong,"No provisional strong signals");
            Check(Guidance.Combine(q,d).Tone==0 && Guidance.Combine(q,d).Title=="暂缓加仓","Neutral cue during conflict");
            Check(Guidance.Combine(p,w).Title=="暂缓加仓" && Guidance.Combine(q,d).Title=="暂缓加仓","Mixed charts");
            Check(Guidance.Combine(null,w).Title=="等待确认" && Guidance.Combine(p,null).Title=="等待确认","Missing one period");
            Check(Guidance.Combine(p,Run(partial,"MA")).Title=="等待确认","Daily chart warming up");
            Check(Guidance.Combine(p,Run(hot,"MA")).Title=="暂缓加仓","Hot daily veto");
            Check(Guidance.Combine(Run(spike,"MA",false),d).Title=="暂缓加仓","Intraday spike veto");
            Check(Guidance.Evaluate(bullish,"unknown",true).Title=="等待确认","Unknown indicator");
            // Identical closes but a long upper wick. KDJ does not confirm the MA trend.
            bullish[94].High+=6;
            Check(!Add(Run(bullish,"KDJ")) && Add(Run(bullish,"MA")),"Selected indicator affects decision");
            bullish[94].Low=double.NaN;
            Check(Run(bullish,"KDJ").Title=="等待确认","Invalid KDJ range");
            bullish[94].High=107;
            bullish[94].Low=100;
            bullish[94].Close=100;
            Check(!Add(Run(bullish,"MA")),"Latest provisional price invalidates setup");
            Check(bullish.Count==95 && bullish[93].Close==Wave(93),"No input mutation");
            var examples=new[]{d,p,w,q,Run(hot,"MA"),Run(flat,"RSI"),Run(partial,"MACD"),Run(early,"BOLL")};
            foreach(var a in examples)
                foreach(var b in examples)
                {
                    var merged=Guidance.Combine(a,b);
                    Check(merged.Reason.Length<=19 && !string.IsNullOrEmpty(merged.Detail),"Merged copy "+merged.Reason);
                }
            Console.WriteLine("Guidance tests passed: {0} assertions.",tests);
        }
    }
}
