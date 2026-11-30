using System;
using System.IO;
using System.Xml.Serialization;

namespace ValeriusEconomy
{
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
                    rollback();
            }
        }

        internal const string BackupSuffix = ".bak";

        internal static T Read<T>(string path, XmlSerializer serializer) where T : class
        {
            using (var stream = File.OpenRead(path))
                return serializer.Deserialize(stream) as T ?? throw Errors.Data(Failure.EmptySave, path);
        }

        internal static bool TryReadBackup<T>(string path, XmlSerializer serializer, out T backup,
            out Exception error) where T : class
        {
            backup = null;
            error = null;
            string backupPath = path + BackupSuffix;
            if (!File.Exists(backupPath))
                return false;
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
                File.Replace(temporary, path, keepBackup ? path + BackupSuffix : null);
            else
                File.Move(temporary, path);
        }
    }
}
