using System.IO;
using System.Xml.Serialization;
using BepInEx;

namespace ValeriusEconomy
{
    internal static class WorldStorage
    {
        internal static string Root => Path.Combine(Paths.ConfigPath, "ValeriusEconomy");
        internal static string WorldPath(long uid) => Path.Combine(Root, $"world_{uid}.xml");
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(EconomyState));

        /// <summary>
        /// Loads the primary save, refusing to silently replace a missing save with an older backup.
        /// </summary>
        internal static EconomyState Load(long uid)
        {
            Directory.CreateDirectory(Root);
            string path = WorldPath(uid);
            if (File.Exists(path))
                return XmlFiles.Read<EconomyState>(path, Serializer);
            if (File.Exists(path + XmlFiles.BackupSuffix))
                throw Errors.Data(Failure.WorldSaveMissing, path);
            return new EconomyState();
        }

        /// <summary>
        /// Checks whether a backup can be read and normalized without restoring it.
        /// </summary>
        internal static bool CheckBackup(long uid, out System.Exception error)
        {
            if (!XmlFiles.TryReadBackup<EconomyState>(WorldPath(uid), Serializer, out var backup, out error))
                return false;
            try
            {
                backup.Normalize();
                return true;
            }
            catch (System.Exception ex)
            {
                error = ex;
                return false;
            }
        }

        internal static EconomyState DeserializeSnapshot(string xml)
        {
            using (var reader = new StringReader(xml))
                return (EconomyState)Serializer.Deserialize(reader);
        }

        /// <summary>
        /// Writes the world economy while retaining the previous save as a backup.
        /// </summary>
        internal static void Save(long uid, EconomyState state)
        {
            XmlFiles.Write(WorldPath(uid), Serializer, state, keepBackup: true);
        }
    }
}
