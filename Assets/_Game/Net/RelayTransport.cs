using System;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using UnityEngine;

namespace GulagRunners.Net
{
    /// <summary>
    /// Unreliable datagram transport over Unity Relay, pumped once per frame on the main thread.
    /// </summary>
    public sealed class RelayTransport : INetTransport
    {
        readonly bool _host;
        RelayServerData _relay;

        NetworkDriver _driver;
        NetworkConnection _peer;
        byte[] _in = new byte[1400];
        bool _open;
        bool _linked;
        string _said = "off";

        public RelayTransport(RelayServerData relay, bool host)
        {
            _relay = relay;
            _host = host;
        }

        public event Action<byte[], int> Received;

        public bool Ready => _open && _driver.IsCreated && _peer.IsCreated && _linked;
        public string Describe => _said;

        public bool Open()
        {
            Close();

            NetworkSettings settings = new NetworkSettings();
            try
            {
                settings.WithRelayParameters(ref _relay);
                _driver = NetworkDriver.Create(settings);

                if (_driver.Bind(NetworkEndpoint.AnyIpv4) != 0)
                {
                    _said = "the relay would not bind";
                    Close();
                    return false;
                }

                if (_host) _driver.Listen();
                else _peer = _driver.Connect();

                _open = true;
                _linked = false;
                _said = _host ? "hosting through the relay" : "joining through the relay";
                return true;
            }
            catch (Exception e)
            {
                _said = $"relay: {e.Message}";
                Close();
                return false;
            }
            finally
            {
                settings.Dispose();
            }
        }

        public void Pump()
        {
            if (!_open || !_driver.IsCreated) return;

            _driver.ScheduleUpdate().Complete();

            if (_host)
            {
                // Always drain Accept() so unexpected extra peers do not clog the driver queue.
                NetworkConnection arrived;
                while ((arrived = _driver.Accept()) != default)
                {
                    if (!_peer.IsCreated)
                    {
                        _peer = arrived;
                        _linked = true;
                        _said = "connected through the relay";
                    }
                    else
                    {
                        _driver.Disconnect(arrived);
                    }
                }
            }

            NetworkEvent.Type what;
            while (_open && _driver.IsCreated &&
                   (what = _driver.PopEvent(out NetworkConnection from,
                                            out DataStreamReader reader))
                   != NetworkEvent.Type.Empty)
            {
                switch (what)
                {
                    case NetworkEvent.Type.Connect:
                        _peer = from;
                        _linked = true;
                        _said = "connected through the relay";
                        break;

                    case NetworkEvent.Type.Data:
                        // Ensure host/guest sees itself as linked if data arrives on a valid connection.
                        if (!_peer.IsCreated && from.IsCreated) _peer = from;
                        if (_peer.IsCreated) _linked = true;
                        Deliver(ref reader);
                        break;

                    case NetworkEvent.Type.Disconnect:
                        if (from == _peer)
                        {
                            _peer = default;
                            _linked = false;
                            _said = "the other player dropped";
                        }
                        break;
                }
            }
        }

        void Deliver(ref DataStreamReader reader)
        {
            int length = reader.Length;
            if (length <= 0) return;
            if (length > _in.Length) _in = new byte[length];

            for (int i = 0; i < length; i++) _in[i] = reader.ReadByte();

            Received?.Invoke(_in, length);
        }

        // EndSend only QUEUES a packet. Unity Transport puts it on the wire at the next
        // ScheduleUpdate, which is the next frame's Pump -- so every input and every pong
        // waited a whole frame before it left the machine, both ways. LanLink flushes
        // once a frame, after everything that frame wanted to say has been said.
        public void Flush()
        {
            if (!_open || !_driver.IsCreated) return;
            _driver.ScheduleFlushSend(default).Complete();
        }

        public void Send(byte[] data, int length)
        {
            if (!Ready || data == null || length <= 0) return;

            try
            {
                if (_driver.BeginSend(_peer, out DataStreamWriter writer) != 0) return;
                for (int i = 0; i < length; i++) writer.WriteByte(data[i]);
                _driver.EndSend(writer);
            }
            catch (Exception) { }
        }

        public void Close()
        {
            _open = false;
            _linked = false;
            _peer = default;

            if (_driver.IsCreated)
            {
                try { _driver.Dispose(); } catch (Exception) { }
            }
            _driver = default;
            _said = "off";
        }
    }
}