using System.Runtime.InteropServices.JavaScript;
using IpadCompile;
using ScratchGround;
using ScratchGround.Kit;

// "bench" measures, "worker" waits for builds, "page" shows the app.
switch (args.FirstOrDefault())
{
    case "bench":
        if (args.Length == 6)
        {
            Bench.Extra = [(args[1], args[2], args[3], args[4], args[5])];
        }

        try { await Bench.RunAsync(Console.WriteLine); } catch (Exception error) { Console.WriteLine(error); }
        break;
    case "page":
        await PageSide.StartAsync();
        break;
}
