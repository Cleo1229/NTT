using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace NTT.Network
{
    /// <summary>
    /// 自動連線（doc/02 第六節）：聽 Server 每秒在區網廣播的 /server/here port(i)，
    /// 封包的來源 IP 就是 Server 的 IP。OscJack 的回呼拿不到來源 IP，所以這裡自己開 UdpClient 收。
    /// 背景執行緒只把結果丟進佇列，NetworkClient 在主執行緒用 <see cref="TryDequeue"/> 取。
    /// </summary>
    public sealed class ServerDiscoveryListener : IDisposable
    {
        private const string Address = "/server/here";

        private readonly UdpClient _udp;
        private readonly Thread _thread;
        private readonly ConcurrentQueue<(string Ip, int Port)> _found = new();
        private volatile bool _running = true;

        public ServerDiscoveryListener(int port)
        {
            _udp = new UdpClient();
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "ServerDiscovery" };
            _thread.Start();
        }

        /// <summary>一次取一筆（區網可能有多台 Server 在廣播，每一筆都要看）。</summary>
        public bool TryDequeue(out string ip, out int port)
        {
            if (_found.TryDequeue(out var item))
            {
                (ip, port) = item;
                return true;
            }

            ip = null;
            port = 0;
            return false;
        }

        private void ReceiveLoop()
        {
            var remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var data = _udp.Receive(ref remote);
                    if (TryParse(data, out var serverPort))
                    {
                        _found.Enqueue((remote.Address.ToString(), serverPort));
                    }
                }
                catch (SocketException)
                {
                    if (!_running)
                    {
                        return;
                    }
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"{nameof(ServerDiscoveryListener)}：{e.Message}");
                }
            }
        }

        // OSC：位址字串（4 bytes 對齊）、",i"（對齊成 4 bytes）、int32 big-endian
        private static bool TryParse(byte[] data, out int port)
        {
            port = 0;
            var addressBytes = Encoding.ASCII.GetBytes(Address);
            var addressLength = Align4(addressBytes.Length + 1);
            if (data.Length < addressLength + 8)
            {
                return false;
            }

            for (var i = 0; i < addressBytes.Length; i++)
            {
                if (data[i] != addressBytes[i])
                {
                    return false;
                }
            }

            if (data[addressBytes.Length] != 0 || data[addressLength] != (byte)',' || data[addressLength + 1] != (byte)'i')
            {
                return false;
            }

            var p = addressLength + 4;
            port = (data[p] << 24) | (data[p + 1] << 16) | (data[p + 2] << 8) | data[p + 3];
            return port > 0 && port < 65536;
        }

        private static int Align4(int n) => (n + 3) & ~3;

        public void Dispose()
        {
            _running = false;
            try { _udp.Close(); } catch (Exception) { /* 關閉時的例外不重要 */ }
        }
    }
}
