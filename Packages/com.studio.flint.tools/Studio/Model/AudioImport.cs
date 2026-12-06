using System;
using System.IO;
using System.Linq;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>
    /// Brings a sound or a piece of music into the game: the file is copied next to the game's other audio and its
    /// name is listed in the mixer, on the bus called "music" for music.
    /// </summary>
    public static class AudioImport
    {
        /// <summary>The endings of the files that can be imported, separated by commas, as the pickers take them.</summary>
        public const string Endings = ".wav,.ogg,.mp3,.aif,.aiff";

        /// <summary>The bus music plays through.</summary>
        public const string MusicBus = "music";

        /// <summary>Where the audio of a game lives: <c>Audio</c> next to its source folder.</summary>
        public static string Folder(string sourceFolder)
        {
            var parent = Path.GetDirectoryName(sourceFolder.TrimEnd('/', '\\'));
            return Path.Combine(string.IsNullOrEmpty(parent) ? "." : parent, "Audio");
        }

        /// <summary>True when the file ending is one a game can play.</summary>
        public static bool IsAudio(string file) =>
            Endings.Split(',').Any(e => file.EndsWith(e, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Copies the file into the audio folder and lists it in the mixer of the source folder. Returns the name the game plays it by.
        /// </summary>
        public static string Import(string sourceFolder, string file, bool music)
        {
            if (!File.Exists(file)) throw new FlintAssetException($"{file} does not exist.");
            if (!IsAudio(file)) throw new FlintAssetException($"{Path.GetFileName(file)} is not a sound; use wav, ogg, mp3 or aiff.");
            var name = Path.GetFileNameWithoutExtension(file);
            var folder = Folder(sourceFolder);
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, Path.GetFileName(file));
            if (Path.GetFullPath(target) != Path.GetFullPath(file)) File.Copy(file, target, true);

            var mixer = MixerDocument.Load(sourceFolder);
            if (music && mixer.Buses.All(b => b.Name != MusicBus)) mixer.Add(MusicBus);
            mixer.Assign(name, music ? MusicBus : AudioMixer.Master);
            mixer.Save(Path.Combine(sourceFolder, MixerDocument.FileName));
            return name;
        }
    }
}
