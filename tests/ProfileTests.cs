using System;
using System.IO;
using System.Linq;

namespace StockFloat
{
    internal static class ProfileTests
    {
        static int checks;
        static void Check(bool ok,string why)
        {
            if(!ok) throw new Exception(why);
            checks++;
        }
        static int Main()
        {
            LocalStore.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"profile-"+Guid.NewGuid().ToString("N"));
            string file=Path.Combine(LocalStore.Folder,"settings.xml");
            try
            {
                var p=new Preferences();
                p.Check();
                Check(!p.ShowSignals && !p.Numbered && !p.Mini && p.Symbols.First()=="sh000001","public defaults");
                ProfileTool.Apply(@"{""symbols"":[""000001"",""000001.SH"",""159915""],""light"":true,""indicator"":""MACD"",""hotkey"":""off""}");
                string previous=File.ReadAllText(file);
                ProfileTool.Apply(File.ReadAllText("examples/numbered.json"));
                p=LocalStore.Read<Preferences>("settings");
                Check(p.Mini && p.Numbered && p.MiniCount==3 && !p.ShowSignals,"numbered preset");
                Check(p.Light && p.Mode=="MACD" && p.Hotkey==3,"preserve unrelated preferences");
                Check(p.Selected=="sz000001" && p.Symbols.SequenceEqual(new[]{"sz000001","sh000001","sz159915"}),"preserve symbols");
                Check(File.ReadAllText(file+".before-profile")==previous,"backup");
                string saved=File.ReadAllText(file);
                foreach(string invalid in new[]{ "{}", "[]", "null", @"{""symbols"":[]}", @"{""symbols"":[""510300"",""sh510300""]}",
                    @"{""signals"":1}", @"{""rows"":9}", @"{""interval"":0}", @"{""indicator"":""EMA""}",
                    @"{""symbols"":[123456]}", @"{""symbols"":[""sh000001&abc""]}", @"{""content"":101}", @"{""startup"":true}" })
                {
                    bool failed=false;
                    try { ProfileTool.Apply(invalid); } catch(InvalidDataException) { failed=true; }
                    Check(failed && File.ReadAllText(file)==saved,"reject bad profile without writing "+invalid);
                }
                File.WriteAllText(file,"broken");
                bool rejected=false;
                try { ProfileTool.Apply(@"{""rows"":1}"); } catch(InvalidOperationException) {rejected=true;}
                Check(rejected && File.ReadAllText(file)=="broken","never overwrite unreadable settings");
                foreach(string example in Directory.GetFiles("examples","*.json"))
                    ProfileTool.Merge(new Preferences(),File.ReadAllText(example));
                Console.WriteLine("Profiles passed: {0} checks",checks);
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally
            {
                File.Delete(file);
                File.Delete(file+".before-profile");
                if(Directory.Exists(LocalStore.Folder)) Directory.Delete(LocalStore.Folder,false);
            }
        }
    }
}
