using System;
using System.Threading;
using TrayCpuMeter;

internal static class NetworkSamplerTest
{
    private static int Main(string[] args)
    {
        int iterations = args.Length > 0 ? int.Parse(args[0]) : 8;
        NetworkSampler sampler = new NetworkSampler();
        double totalSec = 0, totalRx = 0, totalTx = 0;
        DateTime start = DateTime.UtcNow;
        for (int i = 0; i < iterations; i++)
        {
            Thread.Sleep(1000);
            double sec, rxDelta, txDelta, rxRate, txRate;
            bool ok = sampler.Sample(out sec, out rxDelta, out txDelta, out rxRate, out txRate);
            if (ok)
            {
                totalSec += sec;
                totalRx += rxDelta;
                totalTx += txDelta;
                Console.WriteLine(string.Format("{0} ok dt={1:0.00}s rx={2}B tx={3}B rxRate={4} txRate={5}",
                    i, sec, (long)rxDelta, (long)txDelta, NetFormat.FormatRate(rxRate, false), NetFormat.FormatRate(txRate, false)));
            }
            else
            {
                Console.WriteLine(string.Format("{0} baseline/none adapter={1} status={2}", i, sampler.InterfaceName, sampler.Status));
            }
        }
        double elapsed = (DateTime.UtcNow - start).TotalSeconds;
        Console.WriteLine(string.Format("adapter={0} index={1} elapsed={2:0.0}s totalRx={3}B totalTx={4}B ({5} / {6})",
            sampler.InterfaceName, sampler.InterfaceIndex, elapsed, (long)totalRx, (long)totalTx,
            NetFormat.FormatBytes(totalRx), NetFormat.FormatBytes(totalTx)));
        Console.WriteLine("format samples: " + NetFormat.FormatBytes(0) + " " + NetFormat.FormatBytes(1023) + " " +
                          NetFormat.FormatBytes(1024) + " " + NetFormat.FormatBytes(1536) + " " +
                          NetFormat.FormatBytes(1048576 * 2.45) + " " + NetFormat.FormatBytes(1073741824.0 * 1.28) + " " +
                          NetFormat.FormatBytes(1099511627776.0 * 3.5));
        Console.WriteLine("rate samples: " + NetFormat.FormatRate(0, true) + " " + NetFormat.FormatRate(1500, true) + " " +
                          NetFormat.FormatRate(1024 * 156, true) + " " + NetFormat.FormatRate(1024 * 1024 * 2.45, true) + " " +
                          NetFormat.FormatRate(1024.0 * 1024 * 1024 * 1.5, true));
        return 0;
    }
}
