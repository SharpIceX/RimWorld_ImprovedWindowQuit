using System.Reflection;
using HarmonyLib;
using Verse;

namespace SharpIce.RimWorldMod.ImprovedWindowQuit;

public class Main : Mod
{
	public Main(ModContentPack content)
		: base(content)
	{
		var harmony = new Harmony(typeof(Main).Namespace!);
		harmony.PatchAll(Assembly.GetExecutingAssembly());
	}
}
