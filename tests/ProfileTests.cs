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
        static void InstanceChecks()
        {
            var main=AppInstance.FromExe("StockFloat.exe");
            var lab=AppInstance.FromExe("StockFloat.LaB-2.exe");
            Check(main.Name=="StockFloat" && !main.Named && main.MutexName==@"Local\StockFloat.Desktop.v1","legacy defaults");
            Check(lab.Name=="StockFloat.lab-2" && lab.Named && lab.Title.Contains("lab-2"),"stable name");
            Check(lab.Folder!=main.Folder && lab.MutexName!=main.MutexName && lab.RevealName!=main.RevealName &&
                lab.ExitName(13)!=main.ExitName(13),"instance isolation");
            foreach (var name in new[]{"StockFloat.","StockFloat...","StockFloat.a/b","StockFloat.aux.abc","StockFloat.-test"})
            {
                bool failed=false;
                try {new AppInstance(name);} catch(ArgumentException){failed=true;}
                Check(failed,"invalid instance name");
            }

            string root=LocalStore.Folder;
            string source=Path.Combine(root,"settings.xml");
            string before=File.ReadAllText(source);
            LocalStore.Folder=Path.Combine(root,"sandbox");
            try
            {
                ApplyAndCompare(root);
                Check(File.ReadAllText(source)==before,"copy preserves source settings");
            }
            finally
            {
                File.Delete(Path.Combine(LocalStore.Folder,"settings.xml"));
                File.Delete(Path.Combine(LocalStore.Folder,"settings.xml.before-profile"));
                if(Directory.Exists(LocalStore.Folder)) Directory.Delete(LocalStore.Folder,false);
                LocalStore.Folder=root;
            }
        }
        static void ApplyAndCompare(string root)
        {
            bool rejected=false;
            try { ProfileTool.Apply(@"{""symbols"":[""600000""]}",true,root); } catch(InvalidDataException){rejected=true;}
            Check(rejected,"cannot combine copy with replacement");
            ProfileTool.Apply(null,true,root);
            var copy=LocalStore.Read<Preferences>("settings");
            var source=LocalStore.Read<Preferences>("settings",root);
            Check(copy.Symbols.SequenceEqual(source.Symbols) && copy.Selected==source.Selected,"copy selection and order");
            Check(!copy.Light && !copy.Mini && copy.Hotkey==3,"separate preferences and no default key conflict");
            rejected=false;
            try {ProfileTool.Apply(null,true,root);} catch(InvalidDataException){rejected=true;}
            Check(rejected,"cannot overwrite an existing profile when copying");
            ProfileTool.Apply(File.ReadAllText("examples/lilac.json"),true);
            copy=LocalStore.Read<Preferences>("settings");
            Check(copy.Mini && copy.Numbered && copy.MiniRows==3 && !copy.ShowPercent && copy.ShowLine &&
                copy.LineColor=="#C9B5FF" && copy.Hotkey==2,"lilac example");
            ProfileTool.Apply(@"{""showPrice"":false,""showLine"":false,""showCode"":false}",true);
            copy=LocalStore.Read<Preferences>("settings");
            Check(!copy.ShowPrice && !copy.ShowLine && !copy.ShowCode && !copy.ShowPercent,"hide fields independently");
            ProfileTool.Merge(copy,File.ReadAllText("examples/standard.json"));
            Check(copy.ShowPrice && copy.ShowLine && copy.ShowPercent && copy.ShowCode && copy.LineColor=="auto","restore all fields");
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
                InstanceChecks();
                string saved=File.ReadAllText(file);
                foreach(string invalid in new[]{ "{}", "[]", "null", @"{""symbols"":[]}", @"{""symbols"":[""510300"",""sh510300""]}",
                    @"{""showLine"":0}", @"{""showPercent"":""false""}", @"{""lineColor"":""#055""}", @"{""lineColor"":""#FF776644""}",
                    @"{""lineColor"":null}", @"{""lineColor"":""#gg4411""}",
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
