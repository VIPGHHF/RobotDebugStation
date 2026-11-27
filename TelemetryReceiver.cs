using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace RobotDebugStation
{
    internal sealed class TelemetryPacket
    {
        public DateTime ReceivedAt { get; set; }
        public Dictionary<string, double> Values { get; set; }
    }

    internal sealed class TelemetryReceiver : IDisposable
    {
        public const int DefaultPort = 8888;
        public const int PacketLength = 152;
        private static readonly int[] SupportedLengths = { 152, 155, 157 };

        private readonly object _lock = new object();
        private readonly List<TelemetryPacket> _packets = new List<TelemetryPacket>();
        private UdpClient _client;
        private Thread _thread;
        private volatile bool _running;
        private DateTime _startedAt;
        private string _host;
        private int _port;
        private long _received;
        private long _rejected;
        private string _lastError;

        public bool IsRunning { get { return _running; } }
        public long ReceivedCount { get { return Interlocked.Read(ref _received); } }
        public long RejectedCount { get { return Interlocked.Read(ref _rejected); } }
        public string LastError { get { return _lastError; } }

        public void Start(string host, int port)
        {
            if (_running)
                throw new InvalidOperationException("UDP receiver is already running.");

            _host = string.IsNullOrWhiteSpace(host) ? "192.168.4.1" : host.Trim();
            _port = port <= 0 ? DefaultPort : port;
            _client = new UdpClient();
            _client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _client.ExclusiveAddressUse = false;
            _client.Client.Bind(new IPEndPoint(IPAddress.Any, _port));
            _client.EnableBroadcast = true;
            lock (_lock)
            {
                _packets.Clear();
            }
            _startedAt = DateTime.UtcNow;
            _running = true;
            _lastError = "";
            SendHello();
            _thread = new Thread(ReceiveLoop);
            _thread.IsBackground = true;
            _thread.Name = "RobotTelemetryUDP";
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            try
            {
                if (_client != null)
                    _client.Close();
            }
            catch
            {
            }
            _client = null;
            if (_thread != null && _thread.IsAlive)
                _thread.Join(500);
            _thread = null;
        }

        private void SendHello()
        {
            try
            {
                using (UdpClient sender = new UdpClient())
                {
                    sender.EnableBroadcast = true;
                    byte[] hello = System.Text.Encoding.ASCII.GetBytes("HELLO");
                    sender.Send(hello, hello.Length, new IPEndPoint(IPAddress.Parse(_host), _port));
                    sender.Send(hello, hello.Length, new IPEndPoint(IPAddress.Broadcast, _port));
                }
            }
            catch (Exception ex)
            {
                _lastError = "HELLO 发送失败：" + ex.Message;
            }
        }

        private void ReceiveLoop()
        {
            while (_running)
            {
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _client.Receive(ref remote);
                    DateTime now = DateTime.UtcNow;
                    string parseError;
                    Dictionary<string, double> parsed = ParsePacket(data, out parseError);
                    if (parsed == null)
                    {
                        _lastError = parseError ?? "遥测帧解析失败。";
                        Interlocked.Increment(ref _rejected);
                        continue;
                    }
                    TelemetryPacket packet = new TelemetryPacket { ReceivedAt = now, Values = parsed };
                    lock (_lock)
                    {
                        _packets.Add(packet);
                        if (_packets.Count > 20000)
                            _packets.RemoveRange(0, 2000);
                    }
                    Interlocked.Increment(ref _received);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException ex)
                {
                    if (_running)
                    {
                        _lastError = ex.Message;
                        Thread.Sleep(50);
                    }
                }
                catch (Exception ex)
                {
                    if (_running)
                    {
                        _lastError = ex.Message;
                        Thread.Sleep(50);
                    }
                }
            }
        }

        public static Dictionary<string, double> ParsePacket(byte[] data)
        {
            string error;
            return ParsePacket(data, out error);
        }

        public static Dictionary<string, double> ParsePacket(byte[] data, out string error)
        {
            error = "";
            if (data == null)
            {
                error = "收到空遥测帧。";
                return null;
            }
            if (Array.IndexOf(SupportedLengths, data.Length) < 0)
            {
                error = "收到未知遥测帧长度 " + data.Length + " B；当前支持 152/155/157 B。";
                return null;
            }
            if (data.Length < 2 || data[0] != (byte)'W' || data[1] != (byte)'L')
            {
                error = "遥测帧头不是 WL。";
                return null;
            }

            Dictionary<string, double> values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            values["frame_len"] = data.Length;
            values["seq"] = U16(data, 2);
            int offset = 4;
            string[] floats =
            {
                "pitch", "gyroY", "gyroY_raw", "roll", "gyroZ", "fb", "steer", "legH",
                "w1t", "w2t", "vel1", "vel2", "q1_cmd", "q2_cmd", "q3_cmd", "q4_cmd"
            };
            foreach (string key in floats)
            {
                values[key] = F32(data, offset);
                offset += 4;
            }

            values["t_ms"] = U32(data, offset);
            offset += 4;
            values["up_start"] = data[offset++];
            values["eh_flag"] = data[offset++];
            values["gyro_ok"] = data[offset++];
            values["gyroY_off"] = F32(data, offset);
            offset += 4;
            values["imu_cnt"] = U32(data, offset);
            offset += 4;

            for (int i = 1; i <= 4; i++)
                values["err" + i] = data[offset++];
            for (int i = 1; i <= 4; i++)
                values["tmos" + i] = data[offset++];
            for (int i = 1; i <= 4; i++)
                values["tmot" + i] = data[offset++];

            values["can_tx_fail"] = U32(data, offset);
            offset += 4;
            for (int i = 1; i <= 4; i++)
            {
                values["q" + i + "_fb"] = F32(data, offset);
                offset += 4;
            }
            for (int i = 1; i <= 4; i++)
            {
                values["dq" + i + "_fb"] = F32(data, offset);
                offset += 4;
            }
            for (int i = 1; i <= 4; i++)
            {
                values["rx" + i] = U32(data, offset);
                offset += 4;
            }
            values["rx_missed"] = U32(data, offset);
            offset += 4;
            values["rx_fill"] = data[offset];
            offset++;

            if (data.Length >= 155)
            {
                byte state = data[offset++];
                values["lqr_state"] = state;
                values["lqr_active"] = (state & 0x01) != 0 ? 1 : 0;
                values["gate_block"] = (state & 0x02) != 0 ? 1 : 0;
                values["x_sat"] = (state & 0x04) != 0 ? 1 : 0;
                values["scale_zero"] = (state & 0x08) != 0 ? 1 : 0;
                values["x_pos_mm"] = I16(data, offset);
                offset += 2;
            }
            if (data.Length >= 157)
            {
                short raw = I16(data, offset);
                values["trim_int_raw"] = raw;
                values["trim_int"] = raw / 100.0;
                offset += 2;
            }

            if (offset != data.Length)
            {
                error = "遥测帧声明/解析长度不一致：" + offset + " != " + data.Length + " B。";
                return null;
            }
            return values;
        }

        public DataSet Snapshot(double maxSeconds = 120.0)
        {
            List<TelemetryPacket> source;
            lock (_lock)
            {
                source = new List<TelemetryPacket>(_packets);
            }
            if (source.Count == 0)
                return new DataSet { SourceName = "live_udp", SourcePath = _host + ":" + _port, IsLive = true };

            DateTime cutoff = source[source.Count - 1].ReceivedAt.AddSeconds(-Math.Max(2.0, maxSeconds));
            source = source.Where(x => x.ReceivedAt >= cutoff).ToList();
            DateTime origin = source[0].ReceivedAt;

            DataSet data = new DataSet
            {
                SourceName = "live_udp",
                SourcePath = _host + ":" + _port,
                CapturedAt = DateTime.Now,
                IsLive = true
            };
            data.Time = source.Select(x => (x.ReceivedAt - origin).TotalSeconds).ToArray();

            List<string> keys = source.SelectMany(x => x.Values.Keys).Distinct().OrderBy(x => x).ToList();
            foreach (string key in keys)
            {
                double[] values = new double[source.Count];
                for (int i = 0; i < source.Count; i++)
                {
                    double value;
                    values[i] = source[i].Values.TryGetValue(key, out value) ? value : double.NaN;
                }
                data.Channels[key] = values;
            }
            if (data.Channels.ContainsKey("seq"))
                data.Sequence = data.Channels["seq"].Select(x => double.IsNaN(x) ? -1L : Convert.ToInt64(x)).ToArray();

            AddDerived(data);
            data.Metadata["transport"] = "UDP";
            data.Metadata["host"] = _host;
            data.Metadata["port"] = _port.ToString(CultureInfo.InvariantCulture);
            data.Metadata["received_packets"] = ReceivedCount.ToString(CultureInfo.InvariantCulture);
            data.Metadata["rejected_packets"] = RejectedCount.ToString(CultureInfo.InvariantCulture);
            return data;
        }

        public double CurrentRateHz(double windowSeconds = 2.0)
        {
            List<TelemetryPacket> source;
            lock (_lock)
            {
                source = new List<TelemetryPacket>(_packets);
            }
            if (source.Count < 2)
                return 0.0;
            DateTime cutoff = source[source.Count - 1].ReceivedAt.AddSeconds(-windowSeconds);
            int count = source.Count(x => x.ReceivedAt >= cutoff);
            return count / windowSeconds;
        }

        private static void AddDerived(DataSet data)
        {
            for (int i = 1; i <= 4; i++)
            {
                AddScaled(data, "tmos" + i + "_c", "tmos" + i, 100.0 / 255.0);
                AddScaled(data, "tmot" + i + "_c", "tmot" + i, 100.0 / 255.0);
            }
            AddScaled(data, "vel1_out", "vel1", -1.0 / 5.7);
            AddScaled(data, "vel2_out", "vel2", -1.0 / 5.7);
            double[] vel1;
            double[] vel2;
            if (data.Channels.TryGetValue("vel1", out vel1) &&
                data.Channels.TryGetValue("vel2", out vel2))
            {
                int count = Math.Min(vel1.Length, vel2.Length);
                double[] vms = new double[count];
                for (int i = 0; i < count; i++)
                    vms[i] = double.IsNaN(vel1[i]) || double.IsNaN(vel2[i])
                        ? double.NaN
                        : -((vel1[i] + vel2[i]) / 2.0) / 5.7 * 0.069;
                data.Channels["v_ms"] = vms;
            }
        }

        private static void AddScaled(DataSet data, string key, string source, double scale)
        {
            double[] input;
            if (!data.Channels.TryGetValue(source, out input))
                return;
            data.Channels[key] = input.Select(x => x * scale).ToArray();
        }

        private static ushort U16(byte[] data, int offset)
        {
            return (ushort)(data[offset] | (data[offset + 1] << 8));
        }

        private static uint U32(byte[] data, int offset)
        {
            return (uint)(data[offset] | (data[offset + 1] << 8) |
                          (data[offset + 2] << 16) | (data[offset + 3] << 24));
        }

        private static float F32(byte[] data, int offset)
        {
            return BitConverter.ToSingle(data, offset);
        }

        private static short I16(byte[] data, int offset)
        {
            return unchecked((short)(data[offset] | (data[offset + 1] << 8)));
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
