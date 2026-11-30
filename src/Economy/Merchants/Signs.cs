using System;
using System.Linq;
using Jotunn.Managers;
using Jotunn.Entities;
using Jotunn.Configs;
using UnityEngine;

namespace ValeriusEconomy
{
    internal static class Signs
    {
        internal static void Register(ZNetScene scene, GameObject source)
        {
            RegisterSignPiece(scene, source, true);
            RegisterSignPiece(scene, source, false);
        }

        private static void RegisterSignPiece(ZNetScene scene, GameObject source, bool mailbox)
        {
            string name = mailbox ? MailboxUnlock.PrefabName : Prefabs.Leaderboard;
            string label = mailbox ? "Munin Mailbox" : "Economy Leaderboard";
            if (scene.m_prefabs.Any(p => p != null && p.name == name))
                return;
            GameObject prefab = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (prefab == null)
                return;
            prefab.SetActive(false);
            Sign sign = prefab.GetComponent<Sign>();
            if (sign != null)
            {
                if (sign.m_textWidget != null)
                    sign.m_textWidget.enabled = false;
                UnityEngine.Object.DestroyImmediate(sign);
            }
            Piece piece = prefab.GetComponent<Piece>();
            if (piece == null || prefab.GetComponent<ZNetView>() == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.SignComponentsMissing, label));
                UnityEngine.Object.DestroyImmediate(prefab);
                return;
            }
            piece.m_name = label;
            if (!mailbox)
                piece.m_resources = Array.Empty<Piece.Requirement>();
            piece.m_groundPiece = false;
            piece.m_groundOnly = false;
            piece.m_clipGround = false;
            piece.m_clipEverything = true;
            piece.m_allowAltGroundPlacement = false;
            foreach (TerrainModifier modifier in prefab.GetComponentsInChildren<TerrainModifier>(true))
                UnityEngine.Object.DestroyImmediate(modifier);
            foreach (TerrainOp operation in prefab.GetComponentsInChildren<TerrainOp>(true))
                UnityEngine.Object.DestroyImmediate(operation);
            MerchantWear.Strip(prefab);
            RegisterMerchantPrefabs.ConfigureInteractionCollider(prefab, false);
            if (mailbox)
                prefab.AddComponent<MailboxTerminal>();
            else
                prefab.AddComponent<LeaderboardTerminal>();
            prefab.SetActive(true);
            if (piece.m_icon == null)
            {
                GameObject workbench = scene.m_prefabs.FirstOrDefault(p => p != null && p.name == Prefabs.Workbench);
                if (workbench != null)
                    piece.m_icon = workbench.GetComponent<Piece>()?.m_icon;
            }
            PieceConfig config = new PieceConfig
            {
                Name = label,
                Description = mailbox ? "Send mail to merchants and collect deliveries" : "View the world economy leaderboard",
                PieceTable = Prefabs.Hammer,
                Category = "Misc",
                Icon = piece.m_icon
            };
            if (mailbox)
            {
                foreach (var material in Tuning.Mail.Materials)
                    config.AddRequirement(material.Prefab, material.Amount, material.Recover);
            }
            var custom = new CustomPiece(prefab, false, config);
            if (mailbox)
                piece.m_enabled = false;
            if (!PieceManager.Instance.AddPiece(custom))
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.SignRegistrationFailed, label));
        }

    }
}
