using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Smolt;
using Smolt.Runtime;

namespace Delve.Web;

/// <summary>A monster stand-in for measuring a turn's cost in the browser (throwaway).</summary>
public sealed class SpikeMonster(int x, int y)
{
    public int X { get; private set; } = x;
    public int Y { get; private set; } = y;
    public int Hp { get; set; } = 7;

    public void MoveTowards(int x, int y)
    {
        X += Math.Sign(x - X);
        Y += Math.Sign(y - Y);
    }
}

/// <summary>The player's place, as the stand-in world.</summary>
public sealed class SpikeWorld
{
    public int PlayerX { get; } = 20;
    public int PlayerY { get; } = 20;
}

/// <summary>Measures the per-turn cost of calling a goblin's act for each monster (throwaway).</summary>
[SupportedOSPlatform("browser")]
public static partial class SpikeExports
{
    private const string Goblin = """
        let act = (me, world) => {
            if (me.hp > 0) me.moveTowards(world.playerX, world.playerY)
        }
        """;

    [JSExport]
    public static string RunTurns(int monsters, int turns)
    {
        try
        {
            SmoltLang smolt = new(TextWriter.Null, TextWriter.Null);
            smolt.UseBuiltins(Builtins.Safe);
            smolt.AddType<SpikeMonster>();
            smolt.AddType<SpikeWorld>();
            smolt.MaxSteps = 200_000;
            smolt.Run(Goblin);
            if (smolt.Diagnostics.Count > 0)
                return "error: " + smolt.Diagnostics[0];
            ScriptValue act = smolt.GetGlobal<ScriptValue>("act");
            SpikeWorld world = new();
            Random random = new(1);
            SpikeMonster[] all =
            [
                .. Enumerable
                    .Range(0, monsters)
                    .Select(_ => new SpikeMonster(random.Next(40), random.Next(40))),
            ];

            void Turn()
            {
                foreach (SpikeMonster monster in all)
                    smolt.Call(act, monster, world);
            }

            for (int i = 0; i < 5; i++)
                Turn();
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < turns; i++)
                Turn();
            double perTurn = watch.Elapsed.TotalMilliseconds / turns;
            return $"{perTurn:F2} ms a turn for {monsters} monsters over {turns} turns; first at ({all[0].X}, {all[0].Y})";
        }
        catch (Exception error)
        {
            return "error: " + error;
        }
    }
}
