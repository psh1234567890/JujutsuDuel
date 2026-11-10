using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Utilities;

namespace JujutsuDuel.NgoPrototype
{
    internal sealed class DuelNgoClientDelayDriver : INetworkStreamDriverConstructor
    {
        private readonly int delayMs;

        private DuelNgoClientDelayDriver(int delayMs)
        {
            this.delayMs = delayMs;
        }

        internal static bool StartClient(NetworkManager manager, int delayMs)
        {
            if (delayMs == 0) return manager.StartClient();

            var previous = UnityTransport.s_DriverConstructor;
            UnityTransport.s_DriverConstructor = new DuelNgoClientDelayDriver(delayMs);
            try
            {
                return manager.StartClient();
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
            var settings = transport.GetDefaultNetworkSettings();
            settings.WithSimulatorStageParameters(maxPacketCount: 128, mode: ApplyMode.AllPackets, packetDelayMs: delayMs);
            driver = NetworkDriver.Create(settings);
            transport.GetDefaultPipelineConfigurations(ref driver,
                out var fragmentedStages, out var sequencedStages, out var reliableStages);
            unreliableFragmented = CreateDelayedPipeline(ref driver, fragmentedStages);
            unreliableSequenced = CreateDelayedPipeline(ref driver, sequencedStages);
            reliableSequenced = CreateDelayedPipeline(ref driver, reliableStages);
        }

        private static NetworkPipeline CreateDelayedPipeline(ref NetworkDriver driver, NativeArray<NetworkPipelineStageId> stages)
        {
            var simulator = NetworkPipelineStageId.Get<SimulatorPipelineStage>();
            foreach (var stage in stages)
                if (stage == simulator) return driver.CreatePipeline(stages);

            // The simulator adds no packet header. The three pipeline IDs and wire formats stay the same.
            var delayedStages = new NativeArray<NetworkPipelineStageId>(stages.Length + 1, Allocator.Temp);
            NativeArray<NetworkPipelineStageId>.Copy(stages, delayedStages, stages.Length);
            delayedStages[stages.Length] = simulator;
            return driver.CreatePipeline(delayedStages);
        }
    }
}
