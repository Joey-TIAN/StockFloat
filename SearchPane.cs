using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace StockFloat
{
    internal sealed partial class Desk
    {
        static readonly char[] Separators={',',' ','，',';','；','\r','\n','、','\t'};
        static string CatalogPath { get { return Path.Combine(LocalStore.Folder,"securities.gz"); } }
        Securities catalog=Securities.Open(CatalogPath);
        List<Security> matches=new List<Security>();
        int matchIndex,matchOffset;
        bool updatingCatalog, catalogAttempted;
        string[] rawCodes=new string[0];
        bool Searching { get { return !String.IsNullOrWhiteSpace(entry.Text); } }
        bool Batch { get { return rawCodes.Length>1; } }
        void Lookup()
        {
            matchIndex=matchOffset=0;
            rawCodes=new string[0];
            matches.Clear();
            if(Searching)
            {
                string input=entry.Text.Trim().Normalize(NormalizationForm.FormKC);
                var parts=input.Split(Separators,StringSplitOptions.RemoveEmptyEntries);
                if(parts.Length>0)
                {
                    var ids=parts.Select(Market.Normalize).ToArray();
                    if(ids.All(c=>c!=null)) rawCodes=ids;
                    if(Batch)
                    {
                        foreach(string code in ids.Distinct())
                        {
                            Security stock;
                            if(!catalog.Items.TryGetValue(code,out stock))
                                stock=new Security(code,"目录未收录","");
                            matches.Add(stock);
                        }
                    }
                    else matches=catalog.Find(input);
                }
            }
            // A hit from the previous input must never add a different security.
            hits.Clear();
            Redraw();
        }
        async void UpdateCatalog()
        {
            if(updatingCatalog) return;
            catalogAttempted=true;
            updatingCatalog=true;
            Redraw();
            try
            {
                var result=await Task.Run(()=>{
                    var fresh=Securities.Download();
                    fresh.Save(CatalogPath);
                    return fresh;
                });
                if(closing) return;
                catalog=result;
                Lookup();
                if(page=="list") Notify("已更新目录，共 "+catalog.Items.Count+" 条");
            }
            catch(Exception)
            {
                if(!closing && page=="list") Notify("更新失败，继续使用现有目录");
            }
            finally { updatingCatalog=false; if(!closing) Redraw(); }
        }
        void MoveMatch(int delta)
        {
            if(matches.Count==0) return;
            matchIndex=Math.Max(0,Math.Min(matches.Count-1,matchIndex+delta));
            matchOffset=Math.Max(0,Math.Min(matchIndex,Math.Max(matchIndex-ManageRows+1,matchOffset)));
            Redraw();
        }
        void SearchRows()
        {
            string message=Batch ? "批量添加  ·  去重后 "+matches.Count+" 只"
                : matches.Count==0 ? CatalogLabel
                : "找到 "+matches.Count+" 条    ↑ ↓ 选择    回车添加";
            Txt(message,18,106,11.5,Muted);
            if(matches.Count==0)
            {
                bool direct=rawCodes.Length==1;
                Txt(direct ? "此代码未收录" : "没有匹配的证券",186,245,16,Ink,true,1);
                Txt(direct ? "核对市场和代码后，仍可按回车添加" : "试试部分名称、拼音首字母或六位代码",186,278,12,Muted,false,1);
                Txt("也可以点击右上角更新目录",186,303,12,Muted,false,1);
                return;
            }
            for(int i=0;i<ManageRows && matchOffset+i<matches.Count;i++)
            {
                int index=matchOffset+i;
                Security s=matches[index];
                int y=142+i*37;
                bool added=feed.Stocks.ContainsKey(s.Code);
                bool over=Zone(12,y-17,345,34,()=>AddMatch(s),s.Name+"    "+CodeText(s.Code)+"\n"+
                    (added ? "已在自选中，点击查看" : "点击添加自选"));
                if(over || (!Batch && index==matchIndex))
                    Box(12,y-17,345,34,7,Fade(Accent,over ? .16 : .09));
                if(!Batch && index==matchIndex) Box(12,y-8,2.5,16,1,Accent);
                Txt(s.Name,22,y,13.5,Ink,true,0,159);
                Txt(CodeText(s.Code),188,y,11.75,Muted,false,0,77);
                Box(277,y-12,73,24,6,added ? Tint(.055) : Fade(Accent,.11));
                Txt(added ? "已自选" : "＋ 添加",313.5,y,12,added ? Muted : Accent,true,1);
            }
            ScrollBar(125,ManageRows*37,matches.Count,ManageRows,matchOffset);
        }
        string CatalogLabel
        {
            get { return catalog.Updated==DateTime.MinValue ? "基础目录 · 完整代码可直接添加" : "本地目录 "+catalog.Updated.ToString("yyyy-MM-dd"); }
        }
        void AddMatch(Security stock)
        {
            if(feed.Stocks.ContainsKey(stock.Code))
            {
                entry.Clear();
                SelectStock(stock.Code);
                Page("home");
                return;
            }
            AddCodes(new[]{stock.Code},false);
        }
        void AddStocks()
        {
            if(Batch) { AddCodes(rawCodes,true); return; }
            if(matches.Count>0) { AddCodes(new[]{matches[matchIndex].Code},true); return; }
            if(rawCodes.Length==1) { AddCodes(rawCodes,true); return; }
            Notify("输入名称、拼音首字母或证券代码");
        }
    }
}
