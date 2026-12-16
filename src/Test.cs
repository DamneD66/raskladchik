using System; using System.IO; using System.Linq; using System.Collections.Generic; using Raskladchik;
class T {
  static void Main(string[] a) {
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var en = new LangModel(Lang.En, File.OpenRead("/home/claude/build/en.dic.gz"));
    var ru = new LangModel(Lang.Ru, File.OpenRead("/home/claude/build/ru.dic.gz"));
    var d = new Detector(en, ru);
    Console.WriteLine("load ms " + sw.ElapsedMilliseconds);
    if (a.Length > 0 && a[0]=="q") { foreach (var w in a.Skip(2)) { var l = a[1]=="en"?Lang.En:Lang.Ru; bool r=d.ShouldConvert(w,l,null); Console.WriteLine(w+" -> "+r+" "+(r?KeyMap.Convert(w,l):"")+"  "+d.LastReason);} return; }
    // files: lines "lang word" ; mode: correct (expect false) / wrong (expect true)
    foreach (var f in new[]{"ru_dict","en_dict","ru_rare","en_rare"}) {
      var lines = File.ReadAllLines("/home/claude/build/t_"+f+".txt");
      Lang l = f.StartsWith("ru")?Lang.Ru:Lang.En; Lang o = l==Lang.Ru?Lang.En:Lang.Ru;
      int fp=0, tp=0, n=0; var fps=new List<string>(); var fns=new List<string>();
      foreach (var w in lines) { n++;
        if (d.ShouldConvert(w,l,null)) { fp++; if (fps.Count<15) fps.Add(w+" ["+d.LastReason+"]"); }
        var wr = KeyMap.Convert(w,l);
        if (d.ShouldConvert(wr,o,null)) tp++; else if (fns.Count<10) fns.Add(wr+"("+w+") ["+d.LastReason+"]");
      }
      Console.WriteLine("{0}: n={1} ложные={2} ({3:0.00}%)  исправлено={4} ({5:0.0}%)", f,n,fp,100.0*fp/n,tp,100.0*tp/n);
      foreach (var x in fps) Console.WriteLine("   FP "+x);
      foreach (var x in fns) Console.WriteLine("   FN "+x);
    }
    var code = File.ReadAllLines("/home/claude/build/t_code.txt"); int cfp=0;
    foreach (var w in code) if (d.ShouldConvert(w,Lang.En,null)) { cfp++; Console.WriteLine("   CODE FP "+w+" ["+d.LastReason+"]"); }
    Console.WriteLine("code: n="+code.Length+" ложные="+cfp);
  }
}
