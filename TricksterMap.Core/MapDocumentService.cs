using System;
using System.IO;

namespace TricksterMap
{
    public sealed class MapDocumentService
    {
        public MapDocument Load(string md3Path)
        {
            if (!File.Exists(md3Path))
            {
                throw new FileNotFoundException("The specified map file does not exist.", md3Path);
            }

            using (var fileStream = File.Open(md3Path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(fileStream))
            {
                var map = MapDataLoader.Load(reader);
                var document = new MapDocument(md3Path, map);

                if (File.Exists(document.BacPath))
                {
                    map.BacFileSize = (int)new FileInfo(document.BacPath).Length;
                }

                if (File.Exists(document.TilPath))
                {
                    map.TilFileSize = (int)new FileInfo(document.TilPath).Length;
                }

                if (File.Exists(document.LyrPath))
                {
                    map.LyrFileSize = (int)new FileInfo(document.LyrPath).Length;
                }

                return document;
            }
        }

        public void Save(MapDocument document)
        {
            EnsureCompanionFileExists(document.BacPath);
            EnsureCompanionFileExists(document.TilPath);
            EnsureCompanionFileExists(document.LyrPath);

            document.Map.BacFileSize = (int)new FileInfo(document.BacPath).Length;
            document.Map.TilFileSize = (int)new FileInfo(document.TilPath).Length;
            document.Map.LyrFileSize = (int)new FileInfo(document.LyrPath).Length;

            MapSaveHelper.Save(document.Md3Path, document.Map);
        }

        public void ExportMd3(MapDocument document, string destination)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            string target = Path.GetFullPath(destination);
            if (!string.Equals(Path.GetExtension(target), ".md3", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Destination must end in .md3.", nameof(destination));
            if (File.Exists(target) || Directory.Exists(target))
                throw new IOException("Export will not overwrite: " + target);

            // A standalone MD3 still describes the original companion files.
            byte[] bytes = MapSerializer.Serialize(document.Map, document.OriginalLyrDataCount, document.OriginalTileGroupCount);
            MapSaveHelper.Write(target, bytes, overwrite: false);
        }

        private static void EnsureCompanionFileExists(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    string.Format("Required companion file is missing: {0}", Path.GetFileName(path)),
                    path);
            }
        }
    }
}
