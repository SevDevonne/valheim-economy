using System;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using UnityEngine;

namespace ValeriusEconomy
{
    public sealed class MailRecovery
    {
        public string Id
        {
            get; set;
        }
        public MailItem[] Items
        {
            get; set;
        }
        public int[] Delivered
        {
            get; set;
        }
        public bool Applied
        {
            get; set;
        }
    }

    public partial class Plugin
    {
        private static readonly XmlSerializer MailRecoveryXml = new XmlSerializer(typeof(MailRecovery));
        private MailRecovery _mailRecovery;
        private bool _mailRecoveryLoaded, _mailRecoveryBlocked;
        private float _nextMailRecovery;
        private string MailRecoveryPath => Path.Combine(WorldStorage.Root, "mail_" + _mailWorld + "_" + _mailPlayer + ".xml");

        private void ResetMailRecovery()
        {
            _mailRecovery = null;
            _mailRecoveryLoaded = _mailRecoveryBlocked = false;
            _nextMailRecovery = 0;
        }

        private bool PersistMailRecovery()
        {
            try
            {
                XmlFiles.Write(MailRecoveryPath, MailRecoveryXml, _mailRecovery);
                return true;
            }
            catch (Exception ex)
            {
                Log.LogError(Diagnostics.Message(Diagnostic.MailJournalSaveFailed, ex));
                _mailRecoveryBlocked = true;
                return false;
            }
        }

        /// <summary>
        /// Continues pending mail recovery for the current player.
        /// </summary>
        private void UpdateMailRecovery()
        {
            if (_mailWorld == 0 || _mailPlayer == 0 || State == null ||
                (RemoteClient ? _clientWorld != _mailWorld : World.HostUid != _mailWorld))
                return;
            if (!_mailRecoveryLoaded)
            {
                _mailRecoveryLoaded = true;
                try
                {
                    if (File.Exists(MailRecoveryPath))
                        using (var stream = File.OpenRead(MailRecoveryPath))
                            _mailRecovery = (MailRecovery)MailRecoveryXml.Deserialize(stream);
                    _mailRecoveryBlocked = _mailRecovery != null && !_mailRecovery.Applied;
                }
                catch (Exception ex) { _mailRecoveryBlocked = true; Log.LogError(Diagnostics.Message(Diagnostic.MailJournalUnreadable, ex)); }
            }
            if (_mailRecoveryBlocked || _mailRecovery == null || !_mailRecovery.Applied || Time.unscaledTime < _nextMailRecovery)
                return;
            _nextMailRecovery = Time.unscaledTime + 5f;
            AcknowledgeMail();
        }

        /// <summary>
        /// Processes the server's offered mail through the recovery journal.
        /// </summary>
        private void AcceptMailOffer(string id, MailItem[] items)
        {
            if (!_mailRecoveryLoaded)
                UpdateMailRecovery();
            if (_mailRecoveryBlocked || !_mailRecoveryLoaded || _mailWorld == 0 || _mailPlayer == 0)
                return;
            if (_mailRecovery != null)
            {
                if (_mailRecovery.Id == id && _mailRecovery.Applied)
                    AcknowledgeMail();
                return;
            }
            _mailRecovery = new MailRecovery { Id = id, Items = items, Delivered = new int[items.Length] };
            if (!PersistMailRecovery())
                return;
            try
            {
                for (int i = 0; i < items.Length; i++)
                    _mailRecovery.Delivered[i] = StoreMailItem(items[i]);
                _mailRecovery.Applied = true;
                if (!PersistMailRecovery())
                    return;
                AcknowledgeMail();
            }
            catch (Exception ex)
            {
                _mailRecoveryBlocked = true;
                Log.LogError(Diagnostics.Message(Diagnostic.MailCollectionInterrupted, MailRecoveryPath, ex));
            }
        }

        private static int StoreMailItem(MailItem item) =>
            item == null ? 0 : DeliverItems(Player.m_localPlayer, item.Prefab, item.Amount);

        private void AcknowledgeMail()
        {
            if (_mailRecovery == null || !_mailRecovery.Applied || _mailRecoveryBlocked)
                return;
            if (RemoteClient)
            {
                if (NetworkReady)
                    SendMerchantRequest(Request.MailAck, EconomyState.Types.First(), _mailRecovery.Id, 0, _mailRecovery.Delivered);
            }
            else if (TryCompleteClaim(_mailPlayer, _mailRecovery.Id, _mailRecovery.Delivered))
                CompleteMailReceipt(_mailRecovery.Id);
        }

        /// <summary>
        /// Completes the local mail receipt after its items have been processed.
        /// </summary>
        private void CompleteMailReceipt(string id)
        {
            if (_mailRecovery == null || _mailRecovery.Id != id || !_mailRecovery.Applied)
                return;
            try
            {
                File.Delete(MailRecoveryPath);
            }
            catch (Exception ex) { _mailRecoveryBlocked = true; Log.LogError(Diagnostics.Message(Diagnostic.MailJournalCleanupFailed, ex)); return; }
            for (int i = 0; i < _mailRecovery.Items.Length; i++)
            {
                int amount = _mailRecovery.Delivered[i];
                if (amount <= 0)
                    continue;
                string prefab = _mailRecovery.Items[i].Prefab;
                _mailReceipt.TryGetValue(prefab, out long previous);
                _mailReceipt[prefab] = previous + amount;
            }
            _mailRecovery = null;
            _mailSelected.Clear();
            _nativeScrollPositions.Remove("accounting_Mail Received");
            _mailMessage = _mailReceipt.Count > 0 ? null : "No selected items could be delivered.";
            _nativeDirty = true;
        }
    }
}
