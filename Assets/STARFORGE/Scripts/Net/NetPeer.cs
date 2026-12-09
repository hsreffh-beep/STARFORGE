using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Starforge
{
    /// <summary>
    /// One TCP connection: length-prefixed messages, read and written on background threads so the game never waits on
    /// the network. Works the same over a LAN or a virtual one (Radmin VPN, Hamachi, ZeroTier): it is just an IP address.
    /// </summary>
    public class NetPeer
    {
        public const int MaxMessage = 64 << 20;
        readonly TcpClient tcp;
        readonly NetworkStream stream;
        readonly Queue<byte[]> inbox = new Queue<byte[]>();
        readonly Queue<byte[]> outbox = new Queue<byte[]>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool alive = true;
        public string Error;
        public string Address;
        public long BytesIn, BytesOut;
        long queuedBytes;
        public long PendingBytes => Interlocked.Read(ref queuedBytes);

        public bool Alive { get { return alive; } }

        public NetPeer(TcpClient client)
        {
            tcp = client;
            tcp.NoDelay = true;
            tcp.SendBufferSize = 1 << 20;
            tcp.ReceiveBufferSize = 1 << 20;
            stream = tcp.GetStream();
            try { Address = ((IPEndPoint)tcp.Client.RemoteEndPoint).Address.ToString(); } catch { Address = "?"; }
            new Thread(ReadLoop) { IsBackground = true, Name = "net-rx" }.Start();
            new Thread(WriteLoop) { IsBackground = true, Name = "net-tx" }.Start();
        }

        public static NetPeer Connect(string host, int port, int timeoutMs)
        {
            TcpClient c = new TcpClient();
            IAsyncResult r = c.BeginConnect(host, port, null, null);
            if (!r.AsyncWaitHandle.WaitOne(timeoutMs)) { try { c.Close(); } catch { } throw new IOException("нет ответа от " + host + ":" + port); }
            c.EndConnect(r);
            return new NetPeer(c);
        }

        void ReadLoop()
        {
            try
            {
                BinaryReader br = new BinaryReader(stream);
                while (alive)
                {
                    int n = br.ReadInt32();
                    if (n < 0 || n > MaxMessage) throw new IOException("bad frame " + n);
                    byte[] b = br.ReadBytes(n);
                    if (b.Length < n) throw new EndOfStreamException();
                    BytesIn += n + 4;
                    lock (inbox) inbox.Enqueue(b);
                }
            }
            catch (Exception e) { Fail(e); }
        }

        void WriteLoop()
        {
            try
            {
                BinaryWriter bw = new BinaryWriter(stream);
                while (alive)
                {
                    wake.WaitOne(100);
                    while (true)
                    {
                        byte[] b;
                        lock (outbox) { if (outbox.Count == 0) break; b = outbox.Dequeue(); }
                        bw.Write(b.Length);
                        bw.Write(b);
                        BytesOut += b.Length + 4;
                        Interlocked.Add(ref queuedBytes, -(b.Length + 4));
                    }
                    bw.Flush();
                }
            }
            catch (Exception e) { Fail(e); }
        }

        void Fail(Exception e)
        {
            if (!alive) return;
            Error = e is EndOfStreamException ? "соединение закрыто" : e.Message;
            alive = false;
            try { tcp.Close(); } catch { }
        }

        public void Send(byte[] b)
        {
            if (!alive) return;
            lock (outbox)
            {
                Interlocked.Add(ref queuedBytes, b.Length + 4);
                outbox.Enqueue(b);
            }
            wake.Set();
        }

        public int Pending { get { lock (outbox) return outbox.Count; } }

        public bool TryReceive(out byte[] b)
        {
            lock (inbox)
            {
                if (inbox.Count == 0) { b = null; return false; }
                b = inbox.Dequeue();
                return true;
            }
        }

        public void Close()
        {
            if (!alive) return;
            // let the last messages (a goodbye) go out first
            for (int i = 0; i < 20 && Pending > 0; i++) Thread.Sleep(10);
            alive = false;
            wake.Set();
            try { tcp.Close(); } catch { }
        }
    }

    /// <summary>The host's listening socket: new connections are picked up by the game thread.</summary>
    public class NetListener
    {
        readonly TcpListener listener;
        readonly Queue<NetPeer> accepted = new Queue<NetPeer>();
        volatile bool running = true;
        public readonly int Port;

        public NetListener(int port) : this(port, false) { }

        /// <summary>loopbackOnly: this computer only (self-tests, no firewall question).</summary>
        public NetListener(int port, bool loopbackOnly)
        {
            Port = port;
            listener = new TcpListener(loopbackOnly ? IPAddress.Loopback : IPAddress.Any, port);
            listener.Start();
            new Thread(AcceptLoop) { IsBackground = true, Name = "net-accept" }.Start();
        }

        void AcceptLoop()
        {
            while (running)
            {
                try
                {
                    TcpClient c = listener.AcceptTcpClient();
                    NetPeer p = new NetPeer(c);
                    lock (accepted) accepted.Enqueue(p);
                }
                catch { if (!running) return; Thread.Sleep(50); }
            }
        }

        public NetPeer Poll()
        {
            lock (accepted) return accepted.Count > 0 ? accepted.Dequeue() : null;
        }

        public void Stop()
        {
            running = false;
            try { listener.Stop(); } catch { }
        }

        /// <summary>This computer's IPv4 addresses (LAN and VPN adapters), to tell the other players.</summary>
        public static List<string> LocalAddresses()
        {
            List<string> l = new List<string>();
            try
            {
                foreach (IPAddress a in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) l.Add(a.ToString());
            }
            catch { }
            return l;
        }
    }
}
