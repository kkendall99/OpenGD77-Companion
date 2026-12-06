// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// Where the program keeps what it hears, its conversations and its settings:
// a folder of its own under the user's application data. Up to version 1.6 the
// program was called APRS Companion and the folder APRS-Companion. The first
// time a later version starts, it renames that folder, so that nothing heard,
// said or set before is left behind; if the rename cannot be done, it goes on
// using the old folder as it is.

using System;
using System.IO;

namespace OpenGD77Companion.Core
{
    public static class DataFolder
    {
        public const string Name = "OpenGD77-Companion";
        public const string OldName = "APRS-Companion";

        // The folder to use under appData, after moving the old one if that is
        // what there is. detail is told what was done, or why it was not.
        public static string Choose(string appData, Action<string> detail = null)
        {
            string folder = Path.Combine(appData, Name);
            string old = Path.Combine(appData, OldName);
            if (Directory.Exists(folder))
            {
                if (Directory.Exists(old))
                {
                    // An older copy run since the rename has made it again.
                    detail?.Invoke("There is a folder of the program's old name, " + old + ", made by APRS Companion 1.6 or older. It is not used: " +
                                   folder + " is. The old program can be deleted.");
                }
                return folder;
            }
            if (!Directory.Exists(old))
            {
                return folder;
            }
            try
            {
                Directory.Move(old, folder);
                detail?.Invoke("The data folder of APRS Companion, the program's old name, is now " + folder + ".");
                return folder;
            }
            catch (Exception e)
            {
                detail?.Invoke("The data folder " + old + " could not be renamed (" + e.Message + "). It is used as it is.");
                return old;
            }
        }
    }
}
