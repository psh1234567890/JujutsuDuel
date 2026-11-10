using System;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Unity.Jobs;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using UnityEngine;

namespace JujutsuDuel.NgoPrototype
{
    // Keep Unity Transport's connection and reliability layers. Only the Windows
    // host needs a socket that ignores the ICMP reply from an abruptly closed peer.
    internal sealed class DuelNgoWindowsHostDriver : INetworkStreamDriverConstructor
    {
        internal static bool StartHost(NetworkManager manager)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor &&
                Application.platform != RuntimePlatform.WindowsPlayer)
                return manager.StartHost();

            var previous = UnityTransport.s_DriverConstructor;
            UnityTransport.s_DriverConstructor = new DuelNgoWindowsHostDriver();
            try
            {
                return manager.StartHost();
            }
            finally
            {
                UnityTransport.s_DriverConstructor = previous;
            }
        }

        public void CreateDriver(UnityTransport transport, out NetworkDriver driver,
            out NetworkPipeline unreliableFragmented, out NetworkPipeline unreliableSequenced,
            out NetworkPipeline reliableSequenced)
        {
            driver = NetworkDriver.Create(new HostSocket().WrapToUnmanaged(), transport.GetDefaultNetworkSettings());
            transport.GetDefaultPipelineConfigurations(ref driver,
                out var fragmentedStages, out var sequencedStages, out var reliableStages);
            unreliableFragmented = driver.CreatePipeline(fragmentedStages);
            unreliableSequenced = driver.CreatePipeline(sequencedStages);
            reliableSequenced = driver.CreatePipeline(reliableStages);
        }

        private sealed class HostSocket : INetworkInterface
        {
            private const int UdpConnectionResetControl = unchecked((int)0x9800000C);
            private readonly byte[] buffer = new byte[65536];
            private readonly byte[] reportPortUnreachable = new byte[sizeof(int)];
            private EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
            private Socket socket;

            public NetworkEndpoint LocalEndpoint { get; private set; }

            public int Initialize(ref NetworkSettings settings, ref int packetPadding)
            {
                packetPadding = 0;
                return 0;
            }

            public int Bind(NetworkEndpoint endpoint)
            {
                Dispose();
                try
                {
                    socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)
                    {
                        Blocking = false,
                        ExclusiveAddressUse = true,
                        ReceiveBufferSize = 256 * 1024
                    };
                    socket.IOControl(UdpConnectionResetControl, reportPortUnreachable, null);
                    socket.Bind(ToSocketEndpoint(endpoint));
                    LocalEndpoint = ToNetworkEndpoint((IPEndPoint)socket.LocalEndPoint);
                    return 0;
                }
                catch (SocketException exception)
                {
                    Dispose();
                    Debug.LogError("[NGO LAN] UDP bind failed: " + exception.SocketErrorCode);
                    return (int)Unity.Networking.Transport.Error.StatusCode.NetworkSocketError;
                }
            }

            public int Listen() => 0;

            public void Dispose()
            {
                socket?.Dispose();
                socket = null;
                LocalEndpoint = default;
            }

            public JobHandle ScheduleReceive(ref ReceiveJobArguments arguments, JobHandle dependency)
            {
                dependency.Complete();
                if (socket == null) return default;

                for (int i = 0; i < arguments.ReceiveQueue.Capacity; i++)
                {
                    int length;
                    try
                    {
                        if (!socket.Poll(0, SelectMode.SelectRead)) break;
                        length = socket.ReceiveFrom(buffer, SocketFlags.None, ref sender);
                    }
                    catch (SocketException exception) when (exception.SocketErrorCode == SocketError.WouldBlock)
                    {
                        break;
                    }
                    catch (SocketException exception) when (IsPeerError(exception.SocketErrorCode))
                    {
                        continue;
                    }
                    catch (SocketException)
                    {
                        arguments.ReceiveResult.ErrorCode = (int)Unity.Networking.Transport.Error.StatusCode.NetworkSocketError;
                        break;
                    }

                    if (length == 0) continue;
                    if (!arguments.ReceiveQueue.EnqueuePacket(out var packet)) break;
                    if (length > packet.BytesAvailableAtEnd)
                    {
                        packet.Drop();
                        continue;
                    }

                    packet.EndpointRef = ToNetworkEndpoint((IPEndPoint)sender);
                    // Copy full words first, then the tail, without an unsafe assembly.
                    foreach (ulong word in MemoryMarshal.Cast<byte, ulong>(buffer.AsSpan(0, length)))
                        packet.AppendToPayload(word);
                    for (int tail = length - length % sizeof(ulong); tail < length; tail++)
                        packet.AppendToPayload(buffer[tail]);
                }
                return default;
            }

            public JobHandle ScheduleSend(ref SendJobArguments arguments, JobHandle dependency)
            {
                dependency.Complete();
                if (socket == null) return default;

                for (int i = 0; i < arguments.SendQueue.Count; i++)
                {
                    var packet = arguments.SendQueue[i];
                    if (packet.Length == 0) continue;
                    try
                    {
                        MemoryMarshal.CreateReadOnlySpan(ref packet.GetPayloadDataRef<byte>(), packet.Length)
                            .CopyTo(buffer);
                        socket.SendTo(buffer, packet.Length, SocketFlags.None, ToSocketEndpoint(packet.EndpointRef));
                    }
                    catch (SocketException exception) when (IsPeerError(exception.SocketErrorCode) ||
                        exception.SocketErrorCode == SocketError.WouldBlock ||
                        exception.SocketErrorCode == SocketError.NoBufferSpaceAvailable)
                    {
                        // UDP can lose a datagram. Unity Transport handles reliable retries.
                    }
                    finally
                    {
                        packet.Drop();
                    }
                }
                return default;
            }

            private static bool IsPeerError(SocketError error)
            {
                return error == SocketError.ConnectionReset || error == SocketError.ConnectionRefused ||
                    error == SocketError.NetworkReset || error == SocketError.HostUnreachable ||
                    error == SocketError.NetworkUnreachable;
            }

            private static NetworkEndpoint ToNetworkEndpoint(IPEndPoint endpoint)
            {
                return NetworkEndpoint.Parse(endpoint.Address.ToString(), (ushort)endpoint.Port, NetworkFamily.Ipv4);
            }

            private static IPEndPoint ToSocketEndpoint(NetworkEndpoint endpoint)
            {
                return new IPEndPoint(IPAddress.Parse(endpoint.ToFixedStringNoPort().ToString()), endpoint.Port);
            }
        }
    }
}
