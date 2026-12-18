using System;
using System.Collections.Generic;

namespace CorePublic.Levels
{
    /// <summary>
    /// A game's check for its level JSON files (LevelData.levelJson). Write one (usually in an Editor folder) for a game
    /// whose levels come from JSON: the Editor runs it on every save of a level file, before every build, and from
    /// Tools > Reboot > Levels. Found by type (TypeCache), so it needs a public parameterless constructor.
    /// </summary>
    public interface ILevelJsonValidator
    {
        /// <summary>The game's LevelData class; levels made from JSON files get this type.</summary>
        Type LevelDataType { get; }

        /// <summary>Adds the file's problems to errors (the level won't load or build) and notes to warnings.</summary>
        void Validate(string json, string fileName, List<string> errors, List<string> warnings);
    }
}
