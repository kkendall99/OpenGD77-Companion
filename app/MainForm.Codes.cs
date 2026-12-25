// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The DTMF and Morse the radio decoded (core/HeardCodes.cs): taken in as the
// link brings them, and each channel's two logs opened from its Edit window.

using System.Collections.Generic;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private HeardCodeList heardCodes;
        private CodeLogForm codeLogForm;     // open over the channel's Edit window; null otherwise

        // From Begin, once the window can be posted to.
        private void StartCodes()
        {
            heardCodes = new HeardCodeList(Program.DataFolder);
            string problem = heardCodes.Load();
            if (problem != null)
            {
                AddDetail("The DTMF and Morse logs could not be read: " + problem);
            }
            worker.CodeHeard += code =>
            {
                string trouble = heardCodes.Add(code);
                if (trouble != null)
                {
                    AddDetail("The oldest DTMF and Morse could not be let go from " + HeardCodeList.FileName + ": " + trouble);
                }
                ShowCodes();
            };
        }

        private void ShowCodes()
        {
            codeLogForm?.Reload();
            newForm?.ShowCodeCounts();
        }

        // The channel as the radio has it, not as it is being typed.
        private List<HeardCode> CodesOf(HeardCodeKind kind, RadioChannel c)
        {
            return heardCodes.Of(kind, c.Number, c.Name, c.RxHz);
        }

        private void OpenCodeLog(HeardCodeKind kind, RadioChannel c)
        {
            RadioStatus radio = ConnectedRadio();
            string needs = (radio != null && !radio.KnowsCodes) ? Connection.FirmwareForCodes : null;
            using (var form = new CodeLogForm(kind, c.Name, () => CodesOf(kind, c), needs, scale))
            {
                form.SaveAsked += rows => SaveCsv(HeardCode.KindName(kind) + " " + c.Name,
                                                  Count(rows.Count, "entry", "entries") + " of the " + HeardCode.KindName(kind) + " log of " + c.Name,
                                                  () => Csv.HeardCodes(rows), form);
                form.DeleteAsked += rows =>
                {
                    string problem = heardCodes.Delete(rows);
                    if (problem != null)
                    {
                        MessageBox.Show(form, "The log could not be written: " + problem, "Not deleted", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    ShowCodes();
                };
                codeLogForm = form;
                try
                {
                    form.ShowDialog((IWin32Window)newForm ?? this);
                }
                finally
                {
                    codeLogForm = null;
                }
            }
        }
    }
}
