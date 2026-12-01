using System;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NTT.Network
{
    /// <summary>
    /// OscJack 的 <see cref="OscJack.OscClient"/> 只能送同型別、最多 4 個參數的訊息
    /// （Send(string) / Send(string,int) / Send(string,float,float,float,float) 這種固定多載），
    /// 送不出 /pose 這種「字串 + 一串 float + 一串 int」混合型別的訊息。
    /// 這裡照 OSC 1.0 封包格式自己組：address（補零到 4 的倍數）
    /// + type tag 字串（","開頭，依參數順序各補一個字母，補零到 4 的倍數）
    /// + 依 tag 順序排列的參數資料。
    ///
    /// 使用方式：BeginMessage → 依序呼叫 AddString/AddFloat/AddInt → Send。
    /// 只在 Unity 主執行緒呼叫（跟 NetworkClient 其他送出方法一樣）。
    /// </summary>
    public sealed class OscMixedSender : IDisposable
    {
        private readonly Socket _socket;
        private readonly byte[] _sendBuffer = new byte[4096];
        private readonly byte[] _argBuffer = new byte[4096];
        private int _argLength;
        private readonly StringBuilder _tags = new(32);
        private string _address;

        private readonly float[] _tempFloat = new float[1];
        private readonly byte[] _tempFloatBytes = new byte[4];

        public OscMixedSender(string destinationIp, int destinationPort)
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            var dest = new IPEndPoint(IPAddress.Parse(destinationIp), destinationPort);
            _socket.Connect(dest);
        }

        public void BeginMessage(string address)
        {
            _address = address;
            _argLength = 0;
            _tags.Clear();
            _tags.Append(',');
        }

        public void AddString(string value)
        {
            _tags.Append('s');
            AppendStringArg(value);
        }

        public void AddFloat(float value)
        {
            _tags.Append('f');
            _tempFloat[0] = value;
            Buffer.BlockCopy(_tempFloat, 0, _tempFloatBytes, 0, 4);
            _argBuffer[_argLength++] = _tempFloatBytes[3];
            _argBuffer[_argLength++] = _tempFloatBytes[2];
            _argBuffer[_argLength++] = _tempFloatBytes[1];
            _argBuffer[_argLength++] = _tempFloatBytes[0];
        }

        public void AddInt(int value)
        {
            _tags.Append('i');
            _argBuffer[_argLength++] = (byte)(value >> 24);
            _argBuffer[_argLength++] = (byte)(value >> 16);
            _argBuffer[_argLength++] = (byte)(value >> 8);
            _argBuffer[_argLength++] = (byte)value;
        }

        public void Send()
        {
            var length = WriteString(_sendBuffer, 0, _address);
            length = WriteString(_sendBuffer, length, _tags.ToString());
            Buffer.BlockCopy(_argBuffer, 0, _sendBuffer, length, _argLength);
            length += _argLength;
            _socket.Send(_sendBuffer, length, SocketFlags.None);
        }

        private static int WriteString(byte[] buffer, int offset, string value)
        {
            var len = value.Length;
            for (var i = 0; i < len; i++)
            {
                buffer[offset++] = (byte)value[i];
            }

            // OSC 字串以至少一個 0 結尾，再補零到 4 的倍數。
            var len4 = Align4(len + 1);
            for (var i = len; i < len4; i++)
            {
                buffer[offset++] = 0;
            }

            return offset;
        }

        private void AppendStringArg(string value)
        {
            var len = value.Length;
            for (var i = 0; i < len; i++)
            {
                _argBuffer[_argLength++] = (byte)value[i];
            }

            var len4 = Align4(len + 1);
            for (var i = len; i < len4; i++)
            {
                _argBuffer[_argLength++] = 0;
            }
        }

        private static int Align4(int length) => (length + 3) & ~3;

        public void Dispose() => _socket?.Close();
    }
}
