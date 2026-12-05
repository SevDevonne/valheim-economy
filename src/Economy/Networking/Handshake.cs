using System;
using System.Collections.Generic;
using HarmonyLib;
using ValeriusLocationGenerator;

namespace ValeriusYAMM
{
    internal static class Handshake
    {
        private const string Rpc = "YAMM_Build";
        private static readonly HashSet<ZRpc> Verified = new HashSet<ZRpc>();
        internal static void Initialize() => Generator.TerrainChanged += Broadcast;
        internal static void Dispose() => Generator.TerrainChanged -= Broadcast;

        private static void Broadcast()
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            foreach (ZNetPeer peer in ZNet.instance.GetPeers().ToArray())
            {
                if (!peer.IsReady() || !Verified.Contains(peer.m_rpc))
                {
                    continue;
                }

                SendPacket(peer.m_rpc, true);
            }
        }

        private static void SendPacket(ZRpc rpc, bool server)
        {
            try
            {
                var packet = new ZPackage();
                packet.Write(ModIdentity.Version);
                if (server)
                {
                    Generator.WriteTerrain(packet);
                }

                rpc.Invoke(Rpc, packet);
            }
            catch (Exception ex) { Plugin.Log.LogError(string.Format("Could not send Economy version handshake: {0}", ex.Message)); }
        }

        private static void Receive(ZRpc rpc, ZPackage packet)
        {
            Verified.Remove(rpc);
            try
            {
                if (packet.Size() > 2 * 1024 * 1024)
                {

                    throw new System.IO.InvalidDataException("Oversized version handshake");
                }

                string remote = packet.ReadString();
                if (!string.Equals(remote, ModIdentity.Version, StringComparison.Ordinal))
                {
                    Plugin.Log.LogWarning(string.Format("Economy version mismatch. Local={0}, remote={1}", ModIdentity.Version, remote.Length <= 64 ? remote : "invalid version"));
                    return;
                }
                if (!ZNet.instance.IsServer())
                {
                    Generator.ReadTerrain(packet);
                }

                if (packet.GetPos() != packet.Size())
                {

                    throw new System.IO.InvalidDataException("Unexpected version handshake data");
                }

                Verified.Add(rpc);
            }
            catch (Exception ex) { Plugin.Log.LogWarning(string.Format("Economy version handshake failed: {0}", ex.Message)); }
        }

        [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
        private static class Register
        {
            [HarmonyPrefix]
            private static void Prefix(ZNetPeer peer)
            {
                Verified.Remove(peer.m_rpc);
                peer.m_rpc.Register<ZPackage>(Rpc, Receive);
            }
        }

        [HarmonyPatch(typeof(ZNet), "SendPeerInfo")]
        private static class Send
        {
            [HarmonyPrefix]
            private static void Prefix(ZNet __instance, ZRpc rpc)
            {
                SendPacket(rpc, __instance.IsServer());
            }
        }

        [HarmonyPatch(typeof(ZNet), "RPC_PeerInfo")]
        private static class Check
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(ZNet __instance, ZRpc rpc)
            {
                if (Verified.Contains(rpc))
                {

                    return true;
                }

                Plugin.Log.LogWarning("Economy connection refused: missing or incompatible version handshake. Install matching Economy versions on both peers.");
                if (__instance.IsServer())
                {
                    rpc.Invoke("Error", (int)ZNet.ConnectionStatus.ErrorVersion);
                }
                else
                {

                    ZNet.SetExternalError(ZNet.ConnectionStatus.ErrorVersion);
                }

                return false;
            }
        }

        [HarmonyPatch(typeof(ZNet), nameof(ZNet.Disconnect))]
        private static class Disconnect
        {
            [HarmonyPrefix]
            private static void Prefix(ZNetPeer peer) => Verified.Remove(peer.m_rpc);
        }

        [HarmonyPatch(typeof(ZNet), "OnDestroy")]
        private static class Reset
        {
            [HarmonyPrefix]
            private static void Prefix() => Verified.Clear();
        }
    }
}
