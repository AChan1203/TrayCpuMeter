using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

internal static class NetCounterDump
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MIB_IFROW
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string wszName;
        public uint dwIndex, dwType, dwMtu, dwSpeed, dwPhysAddrLen;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] bPhysAddr;
        public uint dwAdminStatus, dwOperStatus, dwLastChange;
        public uint dwInOctets, dwInUcastPkts, dwInNUcastPkts, dwInDiscards, dwInErrors, dwInUnknownProtos;
        public uint dwOutOctets, dwOutUcastPkts, dwOutNUcastPkts, dwOutDiscards, dwOutErrors, dwOutQLen;
        public uint dwDescrLen;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)] public byte[] bDescr;
    }

    [DllImport("iphlpapi.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetIfEntry(ref MIB_IFROW row);

    private static int Main(string[] args)
    {
        int seconds = args.Length > 0 ? int.Parse(args[0]) : 6;
        List<NetworkInterface> all = new List<NetworkInterface>(NetworkInterface.GetAllNetworkInterfaces());
        Dictionary<string, uint[]> first = new Dictionary<string, uint[]>();
        Dictionary<string, int> idxMap = new Dictionary<string, int>();
        foreach (NetworkInterface ni in all)
        {
            int idx = -1;
            try { idx = ni.GetIPProperties().GetIPv4Properties().Index; } catch { }
            idxMap[ni.Name] = idx;
            MIB_IFROW row = new MIB_IFROW();
            row.dwIndex = (uint)idx;
            if (GetIfEntry(ref row) == 0) first[ni.Name] = new uint[] { row.dwInOctets, row.dwOutOctets };
        }
        Thread.Sleep(seconds * 1000);
        foreach (NetworkInterface ni in all)
        {
            uint[] f;
            if (!first.TryGetValue(ni.Name, out f)) continue;
            MIB_IFROW row = new MIB_IFROW();
            row.dwIndex = (uint)idxMap[ni.Name];
            if (GetIfEntry(ref row) != 0) continue;
            uint drx = unchecked(row.dwInOctets - f[0]);
            uint dtx = unchecked(row.dwOutOctets - f[1]);
            Console.WriteLine(string.Format("{0,-28} idx={1,3} {2,-10} rx+={3,10} tx+={4,10} (in={5} out={6})",
                ni.Name, idxMap[ni.Name], ni.OperationalStatus, drx, dtx, row.dwInOctets, row.dwOutOctets));
        }
        return 0;
    }
}
