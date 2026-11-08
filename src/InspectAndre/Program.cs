using System;
using System.IO;
using System.Linq;
using System.Reflection;
class Program {
  static void Main(string[] a) {
    if (a.Length < 1) { Console.WriteLine("usage: InspectAndre <smithbox-dir>"); return; }
    string dir = Path.GetFullPath(a[0]);
    AppDomain.CurrentDomain.AssemblyResolve += (s,e) => {
      var n = new AssemblyName(e.Name).Name + ".dll";
      var p = Path.Combine(dir, n);
      return File.Exists(p) ? Assembly.LoadFrom(p) : null;
    };
    foreach (var name in new[]{"Andre.Core.dll","Andre.Formats.dll"}) {
      try {
        var asm = Assembly.LoadFrom(Path.Combine(dir,name));
        Console.WriteLine("== " + name + " ==");
        foreach (var t in asm.GetTypes().Where(t => t.IsPublic && (t.Name.Contains("Game") || t.Name.Contains("Binder") || t.Name.Contains("Bhd")))) {
          Console.WriteLine(t.FullName);
          if (t.IsEnum) foreach (var v in Enum.GetNames(t)) Console.WriteLine("   " + v);
          foreach (var m in t.GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly).Where(m=>!m.IsSpecialName))
            Console.WriteLine("   " + m);
        }
      } catch (Exception ex) { Console.WriteLine(name + " ERROR: " + ex.Message); }
    }
  }
}
