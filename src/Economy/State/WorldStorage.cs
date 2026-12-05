using System.IO;
using System.Xml.Serialization;

namespace ValeriusYAMM
{
    using global::BepInEx;

    internal static class WorldStorage
    {
        internal static string Root => Path.Combine(Paths.ConfigPath, "ValeriusYAMM");
        internal static string WorldPath(long uid) => Path.Combine(Root, $"world_{uid}.xml");
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(EconomyState));

        // Loads the main save without automatically restoring an older backup.
        internal static EconomyState Load(long uid)
        {
            Directory.CreateDirectory(Root);
            string path = WorldPath(uid);
            if (File.Exists(path))
            {

                return XmlFiles.Read<EconomyState>(path, Serializer);
            }

            if (File.Exists(path + XmlFiles.BackupSuffix))
            {

                throw new System.IO.InvalidDataException(string.Format("Primary economy save is missing: {0}. A backup exists; refusing to create a new economy.", path));
            }

            return new EconomyState();
        }

        internal static bool CheckBackup(long uid, out System.Exception error)
        {
            if (!XmlFiles.TryReadBackup<EconomyState>(WorldPath(uid), Serializer, out var backup, out error))
            {

                return false;
            }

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
            {

                return (EconomyState)Serializer.Deserialize(reader);
            }
        }

        // Writes the world economy while keeping the previous save as a backup.
        internal static void Save(long uid, EconomyState state)
        {
            XmlFiles.Write(WorldPath(uid), Serializer, state, keepBackup: true);
        }
    }
}

namespace ValeriusYAMM
{
    using global::System;

    internal static class XmlFiles
    {
        internal static bool Commit(Action change, Func<bool> save, Action rollback)
        {
            bool committed = false;
            try
            {
                change();
                committed = save();
                return committed;
            }
            finally
            {
                if (!committed)
                {
                    rollback();
                }
            }
        }

        internal const string BackupSuffix = ".bak";

        internal static T Read<T>(string path, XmlSerializer serializer) where T : class
        {
            using (var stream = File.OpenRead(path))
            {

                return serializer.Deserialize(stream) as T ?? throw new System.IO.InvalidDataException(string.Format("Save contains no record: {0}", path));
            }
        }

        internal static bool TryReadBackup<T>(string path, XmlSerializer serializer, out T backup,
            out Exception error) where T : class
        {
            backup = null;
            error = null;
            string backupPath = path + BackupSuffix;
            if (!File.Exists(backupPath))
            {

                return false;
            }

            try
            {
                backup = Read<T>(backupPath, serializer);
                return true;
            }
            catch (Exception ex)
            {
                error = ex;
                return false;
            }
        }

        internal static void Write<T>(string path, XmlSerializer serializer, T value, bool keepBackup = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                serializer.Serialize(stream, value);
                stream.Flush(true);
            }
            if (File.Exists(path))
            {
                File.Replace(temporary, path, keepBackup ? path + BackupSuffix : null);
            }
            else
            {

                File.Move(temporary, path);
            }
        }
    }
}
