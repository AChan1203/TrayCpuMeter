// 网速/流量采样：自动选中默认路由优先级最高且处于活动状态的主网络接口，
// 每秒读取其累计收发字节，求实时速率与增量（供按小时流量统计累计）。
using System;
using System.Collections.Generic;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace TrayCpuMeter
{
    public sealed class NetworkSampler
    {
        private const double ResolveIntervalSeconds = 15.0;
        private const double MaxAccrualSeconds = 15.0;

        private string selectedId = "";
        private string selectedName = "";
        private int selectedIndex = -1;
        private DateTime nextResolveUtc = DateTime.MinValue;

        private bool hasBaseline;
        private ulong lastRx;
        private ulong lastTx;
        private DateTime lastSampleUtc;

        public string InterfaceName { get { return selectedName; } }
        public int InterfaceIndex { get { return selectedIndex; } }
        public string Status { get; private set; }

        // Win32 MIB_IFROW：dwInOctets/dwOutOctets 是接口累计收发总字节（含 IPv4/IPv6，32 位计数，
        // 采样间隔 1 秒时按 uint 回绕差值计算，断网 4GB 回绕也不会丢失增量）。
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MIB_IFROW
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string wszName;
            public uint dwIndex;
            public uint dwType;
            public uint dwMtu;
            public uint dwSpeed;
            public uint dwPhysAddrLen;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] bPhysAddr;
            public uint dwAdminStatus;
            public uint dwOperStatus;
            public uint dwLastChange;
            public uint dwInOctets;
            public uint dwInUcastPkts;
            public uint dwInNUcastPkts;
            public uint dwInDiscards;
            public uint dwInErrors;
            public uint dwInUnknownProtos;
            public uint dwOutOctets;
            public uint dwOutUcastPkts;
            public uint dwOutNUcastPkts;
            public uint dwOutDiscards;
            public uint dwOutErrors;
            public uint dwOutQLen;
            public uint dwDescrLen;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public byte[] bDescr;
        }

        [DllImport("iphlpapi.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetIfEntry(ref MIB_IFROW row);

        public NetworkSampler()
        {
            Status = "初始化";
        }

        public bool Sample(out double seconds, out double rxDelta, out double txDelta,
            out double rxRate, out double txRate)
        {
            seconds = 0;
            rxDelta = 0;
            txDelta = 0;
            rxRate = double.NaN;
            txRate = double.NaN;

            DateTime nowUtc = DateTime.UtcNow;
            if (string.IsNullOrEmpty(selectedId) || nowUtc >= nextResolveUtc)
            {
                try { Resolve(); }
                catch (Exception ex) { Status = ex.GetType().Name + ": " + ex.Message; }
                nextResolveUtc = nowUtc.AddSeconds(ResolveIntervalSeconds);
            }
            if (string.IsNullOrEmpty(selectedId)) return false;

            ulong rx, tx;
            if (!TryReadCounters(selectedId, selectedIndex, out rx, out tx))
            {
                hasBaseline = false;
                selectedId = "";
                selectedName = "";
                selectedIndex = -1;
                Status = "网卡不可用";
                nextResolveUtc = DateTime.MinValue;
                return false;
            }
            if (!hasBaseline)
            {
                lastRx = rx;
                lastTx = tx;
                lastSampleUtc = nowUtc;
                hasBaseline = true;
                return false;
            }

            double dt = (nowUtc - lastSampleUtc).TotalSeconds;
            bool reset = rx < lastRx || tx < lastTx;
            ulong dRx = reset ? 0UL : rx - lastRx;
            ulong dTx = reset ? 0UL : tx - lastTx;
            lastRx = rx;
            lastTx = tx;
            lastSampleUtc = nowUtc;
            if (dt <= 0.2 || reset) return false;
            if (dt > MaxAccrualSeconds)
            {
                // 睡眠/休眠唤醒后首帧：只重建基线，不把整段睡眠时间算成实时速率。
                return false;
            }
            rxRate = dRx / dt;
            txRate = dTx / dt;
            seconds = dt;
            rxDelta = dRx;
            txDelta = dTx;
            return true;
        }

        // 选卡规则：默认路由（Win32_IP4RouteTable 0.0.0.0）+ 接口度量之和最小者优先，
        // 自动排除 VMware/虚拟网桥等没有默认路由的网卡；Radmin VPN 这类高度量 VPN 也不会被误选。
        private void Resolve()
        {
            Dictionary<int, double> routeMetric = new Dictionary<int, double>();
            Dictionary<int, double> adapterMetric = new Dictionary<int, double>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT InterfaceIndex, Metric1, NextHop FROM Win32_IP4RouteTable WHERE Destination='0.0.0.0'"))
                using (ManagementObjectCollection rows = searcher.Get())
                {
                    foreach (ManagementObject row in rows)
                    {
                        try
                        {
                            string nextHop = Convert.ToString(row["NextHop"]);
                            if (string.IsNullOrEmpty(nextHop) || nextHop == "0.0.0.0") continue;
                            int index = Convert.ToInt32(row["InterfaceIndex"]);
                            double metric = Convert.ToDouble(row["Metric1"]);
                            double existing;
                            if (!routeMetric.TryGetValue(index, out existing) || metric < existing)
                                routeMetric[index] = metric;
                        }
                        catch { }
                        finally { row.Dispose(); }
                    }
                }
            }
            catch { }
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT InterfaceIndex, IPConnectionMetric FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE"))
                using (ManagementObjectCollection rows = searcher.Get())
                {
                    foreach (ManagementObject row in rows)
                    {
                        try
                        {
                            int index = Convert.ToInt32(row["InterfaceIndex"]);
                            adapterMetric[index] = Convert.ToDouble(row["IPConnectionMetric"]);
                        }
                        catch { }
                        finally { row.Dispose(); }
                    }
                }
            }
            catch { }

            NetworkInterface[] all;
            try { all = NetworkInterface.GetAllNetworkInterfaces(); }
            catch { all = new NetworkInterface[0]; }

            NetworkInterface best = null;
            double bestMetric = double.MaxValue;
            NetworkInterface bestGateway = null;
            long bestGatewaySpeed = -1;
            foreach (NetworkInterface ni in all)
            {
                try
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    int index = -1;
                    try { index = ni.GetIPProperties().GetIPv4Properties().Index; }
                    catch { index = -1; }
                    double route;
                    if (index >= 0 && routeMetric.TryGetValue(index, out route))
                    {
                        double ifMetric;
                        if (!adapterMetric.TryGetValue(index, out ifMetric)) ifMetric = 0;
                        double effective = route + ifMetric;
                        if (effective < bestMetric)
                        {
                            bestMetric = effective;
                            best = ni;
                        }
                        continue;
                    }
                    if (ni.GetIPProperties().GatewayAddresses.Count > 0 && ni.Speed > bestGatewaySpeed)
                    {
                        bestGatewaySpeed = ni.Speed;
                        bestGateway = ni;
                    }
                }
                catch { }
            }
            if (best == null) best = bestGateway;
            if (best == null)
            {
                foreach (NetworkInterface ni in all)
                {
                    try
                    {
                        if (ni.OperationalStatus != OperationalStatus.Up) continue;
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                            ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                        best = ni;
                        break;
                    }
                    catch { }
                }
            }

            if (best == null)
            {
                selectedId = "";
                selectedName = "";
                selectedIndex = -1;
                Status = "无活动网卡";
                hasBaseline = false;
                return;
            }
            if (best.Id != selectedId)
            {
                hasBaseline = false;
            }
            selectedId = best.Id;
            selectedName = best.Name;
            try { selectedIndex = best.GetIPProperties().GetIPv4Properties().Index; }
            catch { selectedIndex = -1; }
            Status = "正常";
        }

        private static bool TryReadCounters(string id, int index, out ulong rx, out ulong tx)
        {
            rx = 0;
            tx = 0;
            if (index < 0) return false;
            NetworkInterface selected = null;
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.Id == id) { selected = ni; break; }
                }
            }
            catch { return false; }
            if (selected == null) return false;
            try
            {
                if (selected.OperationalStatus != OperationalStatus.Up) return false;
            }
            catch { return false; }

            MIB_IFROW row = new MIB_IFROW();
            row.dwIndex = (uint)index;
            if (GetIfEntry(ref row) != 0) return false;
            rx = row.dwInOctets;
            tx = row.dwOutOctets;
            return true;
        }
    }
}
