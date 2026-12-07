using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            string game = Path.GetFullPath(args[0]);
            AppDomain.CurrentDomain.AssemblyResolve += (sender, evt) =>
            {
                string file = new AssemblyName(evt.Name).Name + ".dll";
                foreach (string folder in new[] { "NuclearOption_Data/Managed", "BepInEx/core" })
                {
                    string path = Path.Combine(game, folder, file);
                    if (File.Exists(path)) return Assembly.LoadFrom(path);
                }
                return null;
            };
            Assembly plugin = Assembly.LoadFrom(Path.GetFullPath(args[1]));
            int targets = 0, classes = 0;
            foreach (Type type in plugin.GetTypes())
            {
                var patches = type.GetCustomAttributes(typeof(HarmonyPatch), false).Cast<HarmonyPatch>().ToArray();
                if (patches.Length == 0) continue;
                classes++;
                var originals = new List<MethodBase>();
                foreach (HarmonyPatch patch in patches)
                {
                    HarmonyMethod info = patch.info;
                    if (info.declaringType == null) continue;
                    MethodInfo original = AccessTools.Method(info.declaringType, info.methodName, info.argumentTypes);
                    if (original == null) throw new Exception("Missing target: " + type.Name);
                    originals.Add(original);
                }
                MethodInfo dynamicTargets = AccessTools.DeclaredMethod(type, "TargetMethods");
                if (dynamicTargets != null)
                    originals.AddRange((IEnumerable<MethodBase>)dynamicTargets.Invoke(null, null));
                if (originals.Count == 0) throw new Exception("No originals: " + type.Name);
                foreach (MethodBase original in originals)
                {
                    foreach (string name in new[] { "Prefix", "Postfix" })
                    {
                        MethodInfo hook = AccessTools.DeclaredMethod(type, name);
                        if (hook == null) continue;
                        foreach (ParameterInfo parameter in hook.GetParameters())
                        {
                            if (parameter.Name.StartsWith("___"))
                            {
                                if (AccessTools.Field(original.DeclaringType, parameter.Name.Substring(3)) == null)
                                    throw new Exception("Missing injected field: " + parameter.Name);
                            }
                            else if (!parameter.Name.StartsWith("__") &&
                                     !original.GetParameters().Any(p => p.Name == parameter.Name))
                                throw new Exception("Missing injected parameter: " + parameter.Name + " in " + original);
                        }
                    }
                    targets++;
                }
                Console.WriteLine(type.Name + ": " + originals.Count + " targets OK");
            }
            if (classes != 10) throw new Exception("Unexpected patch class count: " + classes);
            if (plugin.GetTypes().Any(t => t.Name.Contains("Damage") || t.Name.Contains("Feed")))
                throw new Exception("Damage feed types still present");
            Console.WriteLine("PASS: " + classes + " patch classes, " + targets + " game targets and injected field/parameter names. Damage feed absent.");
            Console.WriteLine("Metadata compatibility only; Unity flight and multiplayer must be tested in game.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
