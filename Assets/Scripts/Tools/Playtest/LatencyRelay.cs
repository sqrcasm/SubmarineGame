#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace SubGame.Playtest
{
    /// <summary>
    /// A UDP relay for the co-op playtest (milestone 3 follow-up): the second diver's build joins the host through it, and it
    /// holds every datagram for a delay with jitter and drops a share of them, both ways, as a home connection does. Loopback
    /// alone has no latency, so without it the two-process test can't stand in for two machines. One client; the host sees the
    /// relay's own port as that client.
    /// </summary>
    public sealed class LatencyRelay : IDisposable
    {
        private readonly UdpClient front, back;
        private readonly IPEndPoint server;
        private readonly int delayMs, jitterMs;
        private readonly double loss;
        private readonly Random random = new Random(7);
        private readonly List<(long due, byte[] data, bool toServer)> pending = new List<(long, byte[], bool)>();
        private readonly Thread thread;
        private volatile bool running = true;
        private IPEndPoint client;

        public int Port { get; }
        public long Forwarded { get; private set; }
        public long Dropped { get; private set; }

        public LatencyRelay(int serverPort, int delayMs, int jitterMs, double loss)
        {
            this.delayMs = delayMs;
            this.jitterMs = jitterMs;
            this.loss = loss;
            server = new IPEndPoint(IPAddress.Loopback, serverPort);
            front = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            back = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            // A datagram to a port that has gone away must not throw on the next receive (Windows reports it as a reset).
            const int SioUdpConnReset = -1744830452;
            front.Client.IOControl(SioUdpConnReset, new byte[] { 0 }, null);
            back.Client.IOControl(SioUdpConnReset, new byte[] { 0 }, null);
            Port = ((IPEndPoint)front.Client.LocalEndPoint).Port;
            thread = new Thread(Run) { IsBackground = true, Name = "Playtest latency relay" };
            thread.Start();
        }

        private void Run()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (running)
            {
                try
                {
                    while (front.Available > 0)
                    {
                        byte[] data = front.Receive(ref any);
                        client = any;
                        Hold(data, true);
                    }

                    while (back.Available > 0)
                    {
                        byte[] data = back.Receive(ref any);
                        Hold(data, false);
                    }

                    long now = Stopwatch.GetTimestamp();
                    for (int i = pending.Count - 1; i >= 0; i--)
                    {
                        if (pending[i].due > now) continue;
                        (long _, byte[] data, bool toServer) = pending[i];
                        pending.RemoveAt(i);
                        if (toServer) back.Send(data, data.Length, server);
                        else if (client != null) front.Send(data, data.Length, client);
                        Forwarded++;
                    }
                }
                catch (SocketException)
                {
                    // the other end is gone for a moment (a restart): keep relaying
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                Thread.Sleep(1);
            }
        }

        private void Hold(byte[] data, bool toServer)
        {
            if (random.NextDouble() < loss)
            {
                Dropped++;
                return;
            }

            double ms = delayMs + (random.NextDouble() * 2.0 - 1.0) * jitterMs;
            pending.Add((Stopwatch.GetTimestamp() + (long)(Math.Max(0.0, ms) * Stopwatch.Frequency / 1000.0), data, toServer));
        }

        public void Dispose()
        {
            running = false;
            thread.Join(500);
            front.Dispose();
            back.Dispose();
        }
    }
}
#endif
