using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace StockFloat
{
    internal sealed class Security
    {
        public readonly string Code, Name, Initials, Key;
        public Security(string code,string name,string initials)
        {
            Code=code;
            Name=name;
            Initials=Compact(initials);
            Key=Compact(name);
        }
        public static string Compact(string text)
        {
            if (String.IsNullOrEmpty(text)) return "";
            return new string(text.Normalize(NormalizationForm.FormKC).ToUpperInvariant()
                .Where(c=>!char.IsWhiteSpace(c) && c!='*' && c!='-' && c!='.').ToArray());
        }
        // Favor a complete match, then a prefix, substring and ordered characters.
        // Allow a single wrong character or a swap for longer terms.
        static int Match(string field,string query,bool fuzzy)
        {
            if (field.Length==0) return 9999;
            if (field==query) return 0;
            int pos=field.IndexOf(query,StringComparison.Ordinal);
            if (pos>=0) return (pos==0 ? 20 : 80+pos)+Math.Min(25,field.Length-query.Length);
            if (!fuzzy || query.Length<2) return 9999;
            int j=0;
            for(int i=0;i<field.Length;i++)
                if (field[i]==query[j] && ++j==query.Length)
                    return 170+3*(i+1-query.Length)+field.Length;
            if (query.Length>=3 && Math.Abs(field.Length-query.Length)<=1 && OneEdit(field,query)) return 320;
            return 9999;
        }
        static bool OneEdit(string a,string b)
        {
            if (a.Length>b.Length) return OneEdit(b,a);
            int i=0;
            while(i<a.Length && a[i]==b[i]) i++;
            if (i==a.Length) return true;
            if (a.Length==b.Length && i+1<a.Length && a[i]==b[i+1] && a[i+1]==b[i])
                return String.CompareOrdinal(a,i+2,b,i+2,a.Length-i-2)==0;
            int left=i+(a.Length==b.Length ? 1 : 0);
            return String.CompareOrdinal(a,left,b,i+1,a.Length-left)==0;
        }
        public int Rank(string query,bool byCode,string exact)
        {
            if (exact==Code) return -1;
            if (byCode)
            {
                int rank=Match(Code.ToUpperInvariant(),query,false);
                return Math.Min(rank,Match(Code.Substring(2),query,false));
            }
            return Math.Min(Match(Key,query,true),Match(Initials,query,true)+5);
        }
    }

    internal sealed class Securities
    {
        public readonly Dictionary<string,Security> Items=new Dictionary<string,Security>(StringComparer.Ordinal);
        public DateTime Updated;
        const string Resource="StockFloat.securities.gz";
        static readonly Regex ValidCode=new Regex(@"^(sh[056]|sz[013]|bj9)[0-9]{5}$",RegexOptions.CultureInvariant);
        static readonly Regex CodeQuery=new Regex(@"^(?:(?:SH|SZ|BJ)[0-9]+|[0-9]+(?:SH|SZ|BJ)?)$");
        static readonly Regex FundRow=new Regex(@"val:""(5\d{5})"",val2:""([^""\\\r\n]{1,36})"",val3:""([a-zA-Z0-9,]{0,64})""");
        public List<Security> Find(string text)
        {
            string query=Security.Compact(text);
            if(query.Length==0 || query.Length>48) return new List<Security>();
            bool code=CodeQuery.IsMatch(query);
            string exact=code ? Market.Normalize(text.Trim().Normalize(NormalizationForm.FormKC)) : null;
            if (code && Regex.IsMatch(query,@"^\d{6}(SH|SZ|BJ)$"))
                query=query.Substring(6)+query.Substring(0,6);
            var candidates=Items.Values.Select(s=>new { Sec=s, Rank=s.Rank(query,code,exact) })
                .Where(x=>x.Rank<1000).ToList();
            int cutoff=candidates.Any(x=>x.Rank<300) ? 300 : 1000;
            return candidates.Where(x=>x.Rank<cutoff)
                .OrderBy(x=>x.Rank).ThenBy(x=>x.Sec.Name.Length)
                .ThenBy(x=>x.Sec.Code,StringComparer.Ordinal).Select(x=>x.Sec).ToList();
        }
        void Add(string code,string name,string initials)
        {
            if (code==null || !ValidCode.IsMatch(code) || String.IsNullOrWhiteSpace(name) ||
                name.Length>40 || name.Any(char.IsControl) || initials==null || initials.Length>64 || initials.Any(char.IsControl))
                return;
            Items[code]=new Security(code,name.Trim(),initials);
        }
        void AddIndices()
        {
            Add("sh000001","上证指数","szzs");
            Add("sh000016","上证50","sz50");
            Add("sh000300","沪深300","hs300");
            Add("sh000905","中证500","zz500");
            Add("sh000852","中证1000","zz1000");
            Add("sh000688","科创50","kc50");
            Add("sh000010","上证180","sz180");
            Add("sz399001","深证成指","szcz");
            Add("sz399006","创业板指","cybz");
            Add("sz399005","中小100","zx100");
            Add("sz399673","创业板50","cyb50");
        }

        // CNINFO currently publishes a sorted A-share block, followed by other
        // categories and a second historical block. Never merge the latter.
        internal void FromCninfo(string json,bool funds)
        {
            var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
            object raw;
            if (root==null || !root.TryGetValue("stockList",out raw) || !(raw is System.Collections.IEnumerable))
                throw new InvalidDataException("证券目录格式变化");
            string previous=null;
            foreach (object item in (System.Collections.IEnumerable)raw)
            {
                var x=item as Dictionary<string,object>;
                if (x==null) continue;
                string code=Convert.ToString(x["code"]),name=Convert.ToString(x["zwjc"]),category=Convert.ToString(x["category"]);
                if(funds)
                {
                    if(category!="ETF" || !code.StartsWith("15",StringComparison.Ordinal)) continue;
                }
                else
                {
                    if(category=="A股")
                    {
                        if(previous!=null && String.CompareOrdinal(code,previous)<0) break;
                        previous=code;
                    }
                    else if(category!="CDR") continue;
                    if(name.Contains("退") || !Regex.IsMatch(code,@"^(?:00|30|60|68|92)\d{4}$")) continue;
                }
                Add(Market.Normalize(code),name,Convert.ToString(x["pinyin"]));
            }
        }
        internal void FromShanghai(string data)
        {
            // Read individual ETF fields as text. The downloaded script is never run.
            foreach(Match match in FundRow.Matches(data))
            {
                string name=match.Groups[2].Value;
                if(name.IndexOf("ETF",StringComparison.OrdinalIgnoreCase)<0) continue;
                Add("sh"+match.Groups[1].Value,name,match.Groups[3].Value.Split(',')[0]);
            }
        }
        void Validate()
        {
            if(Items.Count<5000 || Items.Count>20000 || !Items.ContainsKey("sh600519") ||
                !Items.ContainsKey("sz000001") || !Items.ContainsKey("sh603893") ||
                !Items.ContainsKey("sh510300") || !Items.ContainsKey("sz159915") ||
                Items.ContainsKey("sz000003") || Items.ContainsKey("sh600001") ||
                Items.Keys.Count(k=>k.StartsWith("bj",StringComparison.Ordinal))<100)
                throw new InvalidDataException("目录校验未通过，保留原目录");
        }
        public static Securities Download()
        {
            var list=new Securities{Updated=DateTime.UtcNow.AddHours(8).Date};
            const string cn="https://www.cninfo.com.cn/";
            const string sse="https://www.sse.com.cn/";
            list.FromCninfo(Market.Get(cn+"new/data/szse_stock.json",Encoding.UTF8,cn),false);
            list.FromCninfo(Market.Get(cn+"new/data/fund_stock.json",Encoding.UTF8,cn),true);
            list.FromShanghai(Market.Get(sse+"js/common/ssesuggestdataAll.js",Encoding.UTF8,sse));
            list.AddIndices();
            list.Validate();
            return list;
        }
        public void Save(string path)
        {
            Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            using(var file=File.Create(path+".tmp"))
            using(var zip=new GZipStream(file,CompressionMode.Compress))
            using(var w=new StreamWriter(zip,new UTF8Encoding(false)))
            {
                w.WriteLine(Updated.ToString("yyyyMMdd",CultureInfo.InvariantCulture));
                foreach(var s in Items.Values.OrderBy(x=>x.Code,StringComparer.Ordinal))
                    w.WriteLine(s.Code+"\t"+s.Name+"\t"+s.Initials);
            }
            if(File.Exists(path)) File.Replace(path+".tmp",path,null);
            else File.Move(path+".tmp",path);
        }
        static Securities Load(Stream stream)
        {
            var list=new Securities();
            using (var zip=new GZipStream(stream,CompressionMode.Decompress))
            using (var reader=new StreamReader(zip,Encoding.UTF8))
            {
                list.Updated=DateTime.ParseExact(reader.ReadLine(),"yyyyMMdd",CultureInfo.InvariantCulture);
                string line;
                int rows=0;
                while((line=reader.ReadLine())!=null)
                {
                    if(++rows>20000) throw new InvalidDataException();
                    string[] fields=line.Split('\t');
                    if(fields.Length==3) list.Add(fields[0],fields[1],fields[2]);
                }
            }
            list.Validate();
            return list;
        }
        public static Securities Open(string path)
        {
            Securities builtin=null;
            using(var stream=typeof(Securities).Assembly.GetManifestResourceStream(Resource))
                if(stream!=null) builtin=Load(stream);
            if(File.Exists(path))
            {
                try
                {
                    using(var stream=File.OpenRead(path))
                    {
                        var cached=Load(stream);
                        if(builtin==null || cached.Updated>=builtin.Updated) return cached;
                    }
                }
                catch(Exception) { /* A corrupt local update must not prevent offline lookup. */ }
            }
            if (builtin!=null) return builtin;
            // Keep the public release independent of third-party data snapshots.
            // A full catalog can be fetched locally from the watchlist.
            var basic=new Securities();
            basic.AddIndices();
            basic.Add("sz000001","平安银行","PAYH");
            basic.Add("sh600000","浦发银行","PFYH");
            basic.Add("sh600519","贵州茅台","GZMT");
            basic.Add("sh510300","沪深300ETF","HS300ETF");
            basic.Add("sz159915","创业板ETF","CYBETF");
            return basic;
        }
    }
}
