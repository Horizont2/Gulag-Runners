using System;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;

namespace GulagRunners.Net
{
    /// <summary>
    /// Datagrams between up to four devices through one Relay allocation: the session's host
    /// listens and every guest connects to it, so a guest only ever talks to the host and the
    /// host passes on what one guest says to the others. Every squad packet starts
    /// [kind][seat], and that seat is how the host learns which connection is which.
    /// Pumped once per frame on the main thread, like <see cref="RelayTransport"/>.
    /// </summary>
    public sealed class SquadHub
    {
        public const int Seats = 4;

        readonly bool _host;
        readonly int _mySeat;
        RelayServerData _relay;

        NetworkDriver _driver;
        NetworkConnection _toHost;
        readonly NetworkConnection[] _bySeat = new NetworkConnection[Seats];
        byte[] _in = new byte[1400];
        bool _open;
        bool _linked;
        string _said = "off";

        public SquadHub(RelayServerData relay, bool host, int mySeat)
        {
            _relay = relay;
            _host = host;
            _mySeat = mySeat;
        }

        /// <summary>A packet arrived. The seat is the connection's on the host, -1 on a guest.</summary>
        public event Action<int, byte[], int> Received;

        public bool IsHost => _host;
        public int MySeat => _mySeat;
        public string Describe => _said;

        /// <summary>Host: listening. Guest: connected to the host.</summary>
        public bool Linked => _open && _driver.IsCreated && (_host || _linked);

        /// <summary>Host only: this seat's device has said something and is still connected.</summary>
        public bool Knows(int seat) =>
            _host && seat >= 0 && seat < Seats && _bySeat[seat].IsCreated;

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
                else _toHost = _driver.Connect();

                _open = true;
                _linked = false;
                _said = _host ? "hosting the squad" : "joining the squad";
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
                // Accepted connections stay anonymous until their first packet names a seat.
                while (_driver.Accept() != default) { }
            }

            NetworkEvent.Type what;
            while (_open && _driver.IsCreated &&
                   (what = _driver.PopEvent(out NetworkConnection from, out DataStreamReader reader))
                   != NetworkEvent.Type.Empty)
            {
                switch (what)
                {
                    case NetworkEvent.Type.Connect:
                        if (!_host && from == _toHost)
                        {
                            _linked = true;
                            _said = "connected to the squad";
                        }
                        break;

                    case NetworkEvent.Type.Data:
                        Deliver(from, ref reader);
                        break;

                    case NetworkEvent.Type.Disconnect:
                        if (_host)
                        {
                            for (int s = 0; s < Seats; s++)
                                if (_bySeat[s] == from) _bySeat[s] = default;
                        }
                        else if (from == _toHost)
                        {
                            _linked = false;
                            _said = "the host dropped";
                        }
                        break;
                }
            }
        }

        void Deliver(NetworkConnection from, ref DataStreamReader reader)
        {
            int length = reader.Length;
            if (length <= 0) return;
            if (length > _in.Length) _in = new byte[length];
            for (int i = 0; i < length; i++) _in[i] = reader.ReadByte();

            int seat = -1;
            if (_host)
            {
                if (length < 2) return;
                seat = _in[1];
                if (seat >= Seats || seat == _mySeat) return;
                _bySeat[seat] = from;
            }
            else
            {
                _linked = true;
            }

            Received?.Invoke(seat, _in, length);
        }

        /// <summary>Put everything queued on the wire now, not at the next Pump.</summary>
        public void Flush()
        {
            if (!_open || !_driver.IsCreated) return;
            _driver.ScheduleFlushSend(default).Complete();
        }

        /// <summary>Guest: to the host. Host: to every seat it knows.</summary>
        public void Send(byte[] data, int length) => SendAllBut(-1, data, length);

        /// <summary>Host: to every known seat except one. Guest: to the host.</summary>
        public void SendAllBut(int skip, byte[] data, int length)
        {
            if (!Linked) return;
            if (!_host) { Put(_toHost, data, length); return; }
            for (int s = 0; s < Seats; s++)
                if (s != skip && _bySeat[s].IsCreated) Put(_bySeat[s], data, length);
        }

        /// <summary>Host only: to one seat.</summary>
        public void SendTo(int seat, byte[] data, int length)
        {
            if (!_host || !Linked || seat < 0 || seat >= Seats || !_bySeat[seat].IsCreated) return;
            Put(_bySeat[seat], data, length);
        }

        void Put(NetworkConnection to, byte[] data, int length)
        {
            if (!to.IsCreated || data == null || length <= 0) return;
            try
            {
                if (_driver.BeginSend(to, out DataStreamWriter writer) != 0) return;
                for (int i = 0; i < length; i++) writer.WriteByte(data[i]);
                _driver.EndSend(writer);
            }
            catch (Exception) { }
        }

        public void Close()
        {
            _open = false;
            _linked = false;
            _toHost = default;
            for (int s = 0; s < Seats; s++) _bySeat[s] = default;

            if (_driver.IsCreated)
            {
                try { _driver.Dispose(); } catch (Exception) { }
            }
            _driver = default;
            _said = "off";
        }
    }
}
