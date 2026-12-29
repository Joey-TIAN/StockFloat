using System;
using System.Linq;
using StockFloat;

static class CatalogTool
{
    static int Main(string[] args)
    {
        try
        {
            var catalog=Securities.Download();
            catalog.Save(args[0]);
            var rows=Securities.Open(args[0]).Items.Values;
            foreach(var g in rows.GroupBy(x=>x.Code.Substring(0,2)+(x.Code.StartsWith("sh5") || x.Code.StartsWith("sz1") ? " ETF" : "")))
                Console.WriteLine("{0} {1}",g.Key,g.Count());
            Console.WriteLine("Verified catalog {0:yyyy-MM-dd} with {1} names.",catalog.Updated,rows.Count());
            foreach (var query in new[]{"芯微","瑞微","rxw","茅台","太湖远大","510300","000001","创业板ETF"})
                Console.WriteLine("{0}: {1}",query,String.Join("  ",catalog.Find(query).Take(5).Select(x=>x.Code+" "+x.Name+" "+x.Initials)));
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
