using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace StockFloat
{
    internal static class CatalogTests
    {
        static int count;
        static void Check(bool ok,string message)
        {
            count++;
            if (!ok) throw new Exception(message);
        }
        static int Main()
        {
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"catalog-"+Guid.NewGuid().ToString("N")+".gz");
            try
            {
                var c=Securities.Open(path);
                int builtin=c.Items.Count;
                Check(builtin>=16 && c.Items.ContainsKey("sh000001"),"offline starter catalog");
                c.FromCninfo(@"{""stockList"":[
                    {""code"":""301160"",""zwjc"":""样例科技"",""pinyin"":""YLKJ"",""category"":""A股""},
                    {""code"":""603893"",""zwjc"":""瑞芯微"",""pinyin"":""RXW"",""category"":""A股""},
                    {""code"":""688037"",""zwjc"":""芯源微"",""pinyin"":""XYW"",""category"":""A股""},
                    {""code"":""688052"",""zwjc"":""纳芯微"",""pinyin"":""NXW"",""category"":""A股""},
                    {""code"":""920118"",""zwjc"":""太湖远大"",""pinyin"":""THYD"",""category"":""A股""},
                    {""code"":""600001"",""zwjc"":""历史名称"",""pinyin"":""LSMC"",""category"":""A股""}]} ",false);
                c.FromShanghai(@"val:""510300"",val2:""沪深300ETF"",val3:""HS300ETF""");
                c.FromCninfo(@"{""stockList"":[{""category"":""ETF"",""code"":""159915"",""zwjc"":""创业板ETF"",""pinyin"":""CYBETF""}]}",true);
                Check(!c.Items.ContainsKey("sh600001") && !c.Items.ContainsKey("sz000003"),"exclude historical block");
                Check(c.Find("贵州茅台").First().Code=="sh600519","exact name");
                Check(c.Find("贵州毛台").Any(x=>x.Code=="sh600519"),"one misspelled character");
                Check(c.Find("瑞微").Any(x=>x.Code=="sh603893"),"non-contiguous match");
                Check(c.Find("瑞芯微").First().Code=="sh603893","symbol short name");
                Check(c.Find("芯微").Any(x=>x.Code=="sh603893") && c.Find("芯微").Any(x=>x.Code=="sh688052"),"substring");
                Check(c.Find("芯微").Any(x=>x.Code=="sh688037"),"non-contiguous after substring");
                Check(c.Find("RXW").First().Code=="sh603893" && c.Find("ｒｘｗ").First().Code=="sh603893","pinyin initials");
                Check(c.Find("30116").Any(x=>x.Code=="sz301160"),"partial digits");
                Check(c.Find("沪深300").First().Code=="sh000300","index before ETF");
                Check(c.Find("000001").First().Code=="sz000001" && c.Find("000001").Any(x=>x.Code=="sh000001"),"ambiguous numeric code");
                Check(c.Find("000001.SH").First().Code=="sh000001","market suffix");
                Check(c.Find("sz000001").First().Code=="sz000001","market prefix");
                Check(c.Find("太湖远大").First().Code=="bj920118","Beijing");
                Check(c.Find("沪深300ETF").Any(x=>x.Code=="sh510300"),"Shanghai ETF");
                Check(c.Find("创业板ETF").Any(x=>x.Code=="sz159915"),"Shenzhen ETF");
                Check(c.Find("完全不存在的公司123").Count==0 && c.Find("  ").Count==0,"absent and empty");
                Check(c.Find("贵州茅台").All(x=>x.Code!="sz000001"),"unrelated symbol");
                Check(c.Find("603893").Count==1,"no nearby numeric typos");
                // Exercise validation with a synthetic full-size catalog.
                for(int i=0;i<5120;i++) {
                    string code=i<5000 ? "sz"+(300000+i) : "bj"+(915000+i);
                    if(!c.Items.ContainsKey(code)) c.Items[code]=new Security(code,"测试"+i,"TEST");
                }
                c.Updated=DateTime.UtcNow.Date.AddDays(1);
                c.Save(path);
                Check(Securities.Open(path).Items.Count==c.Items.Count,"reload offline catalog");
                File.WriteAllBytes(path,new byte[]{3,4,5,6,7});
                Check(Securities.Open(path).Items.Count==builtin,"corrupt local update falls back to built-in");
                var watch=Stopwatch.StartNew();
                for (int i=0;i<60;i++) c.Find(new []{"芯","600","gzmt","沪深","瑞芯微","创业板ETF"}[i%6]);
                Console.WriteLine("Directory fixture: {0} entries. {1} checks. Mean lookup {2:0.00} ms.",c.Items.Count,count,watch.Elapsed.TotalMilliseconds/60);
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally { if(File.Exists(path)) File.Delete(path); }
        }
    }
}
