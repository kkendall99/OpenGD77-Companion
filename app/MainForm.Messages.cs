// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The Messages page: the conversations on the left, the most recent first;
// the one picked on the right, set out as a phone sets out a conversation
// (ChatView.cs), under a strip that names it and over a strip with the boxes
// to write in. The Messenger (core) does the work:
// acknowledging, sending again until answered. A message still going out has
// a "Stop trying" button under it; a conversation is deleted with the button
// over it, a right-click on its row, or the Delete key. A search box over the
// list keeps the conversations that have what is typed in it, in a callsign or
// a message, and marks it where it is found. A message for this station
// makes a sound and flashes the taskbar button when the window is not in
// front (both can be turned off on the Settings page), and the page's tab
// says how many are new until they have been seen.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Media;
using System.Windows.Forms;
using OpenGD77Companion.Core;

namespace OpenGD77Companion
{
    public sealed partial class MainForm
    {
        private Panel messagesPage;
        private Panel messagesOver;                  // the strip over the conversations: the keys and the search
        private FlatButton commonServices;           // on APRS only (PlaceMessageKeys)
        private Panel commonServicesGap;
        private int messagesOverHeight;              // without Common Services
        private DataList conversations;
        private InputBox messageSearch;
        private string messageFind = "";             // what the search box looks for; "" for nothing
        private TextLabel conversationTitle;
        private Panel conversationTitleBar;
        private FlatButton deleteConversation;
        private bool deleteOffered;                  // asked of this, not of the button: a button on a page not showing says it is not visible
        private ChatView conversation;
        private InputBox messageTo;
        private InputBox messageText;
        private TextLabel messageLeft;
        private FlatButton messageSend;
        private string currentPeer;                  // the conversation shown; null for none
        private bool fillingConversations;
        private readonly List<string> peerRows = new List<string>();
        private readonly HashSet<ChatMessage> unread = new HashSet<ChatMessage>();

        private Panel BuildMessagesPage()
        {
            messagesPage = NewPage();

            // Left: who.
            var left = new Card { Dock = DockStyle.Left, Width = S(300) };
            messagesPage.Resize += (s, e) =>
            {
                int width = (messagesPage.Width < S(900)) ? S(250) : S(300);
                if (left.Width != width)
                {
                    left.Width = width;
                }
            };
            var newMessage = new FlatButton { Text = "New message", Kind = ButtonKind.Primary, Icon = Glyph.Plus, Font = Theme.BodyBold, Dock = DockStyle.Top, Height = S(46) };
            newMessage.Click += (s, e) => StartMessageTo(null);
            commonServices = new FlatButton { Text = "Common Services", Icon = Glyph.Question, Dock = DockStyle.Top, Height = S(40) };
            commonServices.Click += (s, e) => OpenServices();
            messageSearch = new InputBox { Icon = Glyph.Search, Cue = "Search the messages", EscapeClears = true, Dock = DockStyle.Top, Height = S(40) };
            messageSearch.Box.TextChanged += (s, e) => OnMessageSearch();
            messageSearch.Box.KeyDown += (s, e) =>
            {
                // Enter: the first conversation found, when the one open is not among them.
                if (e.KeyCode == Keys.Enter && messageFind.Length > 0 && peerRows.Count > 0 && SelectedPeer() == null)
                {
                    ShowConversation(peerRows[0]);
                    RefreshConversations();
                }
                else if (e.KeyCode == Keys.Down && peerRows.Count > 0)
                {
                    e.SuppressKeyPress = true;
                    conversations.Focus();
                }
            };
            conversations = new DataList
            {
                Dock = DockStyle.Fill,
                ShowHeader = false,
                RowHeight = S(64),
                AccessibleName = "Conversations",
                EmptyText = "No conversations yet.",
            };
            conversations.Add("Station", S(100), fill: true);
            conversations.PaintRow = PaintConversationRow;
            conversations.SelectedIndexChanged += (s, e) =>
            {
                int row = conversations.SelectedIndex;
                if (!fillingConversations && row >= 0 && row < peerRows.Count)
                {
                    ShowConversation(peerRows[row]);
                }
            };
            // A right-click picks the row first, so the menu is about the
            // conversation it was opened on.
            ContextMenuStrip rowMenu = Menus.Make();
            Menus.Add(rowMenu, "Delete this conversation...", () => AskDeleteConversation(SelectedPeer()));
            rowMenu.Opening += (s, e) => e.Cancel = SelectedPeer() == null;
            conversations.ContextMenuStrip = rowMenu;
            conversations.RowDelete += row => AskDeleteConversation(SelectedPeer());
            var saveAll = new FlatButton { Text = "Save all as CSV...", Icon = Glyph.Download, Dock = DockStyle.Fill };
            saveAll.Click += (s, e) => SaveMessagesCsv();
            // Over the list and under it, a strip each: the services, the key that
            // starts a message and the search; the key that saves.
            int pad = S(10);
            Panel kindKeys = BuildMessageKindKeys();
            var over = new Panel { Dock = DockStyle.Top, Height = pad + kindKeys.Height + pad + newMessage.Height + pad + messageSearch.Height + pad, BackColor = Theme.Legend, Padding = new Padding(pad) };
            over.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, over.Height - Theme.EdgeWidth, over.Width);
            over.Resize += (s, e) => over.Invalidate();
            over.Controls.Add(messageSearch);
            over.Controls.Add(new Panel { Dock = DockStyle.Top, Height = pad, BackColor = Theme.Legend });
            over.Controls.Add(newMessage);
            commonServicesGap = new Panel { Dock = DockStyle.Top, Height = pad, BackColor = Theme.Legend };
            over.Controls.Add(commonServicesGap);
            over.Controls.Add(commonServices);
            over.Controls.Add(new Panel { Dock = DockStyle.Top, Height = pad, BackColor = Theme.Legend });
            over.Controls.Add(kindKeys);
            messagesOver = over;
            messagesOverHeight = over.Height;
            var under = new Panel { Dock = DockStyle.Bottom, Height = pad + S(40) + pad, BackColor = Theme.Legend, Padding = new Padding(pad) };
            under.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, 0, under.Width);
            under.Resize += (s, e) => under.Invalidate();
            under.Controls.Add(saveAll);
            left.Controls.Add(conversations);
            left.Controls.Add(over);
            left.Controls.Add(under);
            TabOrder(aprsKey, dmrKey, commonServices, newMessage, messageSearch);
            TabOrder(over, conversations, under);

            // Right: the conversation, and the box to write in.
            Card right = FillCard();
            var titleBar = new Panel { Dock = DockStyle.Top, Height = S(54), BackColor = Theme.Legend };
            conversationTitleBar = titleBar;
            conversationTitle = Words.Line("Pick a conversation on the left, or press New message.", Theme.Heading, Theme.Text);
            deleteConversation = new FlatButton { Text = "Delete conversation", Kind = ButtonKind.Quiet, Icon = Glyph.Trash, Height = S(38), Visible = false };
            deleteConversation.Click += (s, e) => AskDeleteConversation(currentPeer);
            conversationSub = Words.Line("", Theme.Small, Theme.TextMuted);
            titleBar.Controls.Add(conversationTitle);
            titleBar.Controls.Add(conversationSub);
            titleBar.Controls.Add(deleteConversation);
            titleBar.Resize += (s, e) => PlaceConversationTitle();
            titleBar.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, titleBar.Height - Theme.EdgeWidth, titleBar.Width);
            conversation = new ChatView { Dock = DockStyle.Fill, EmptyGlyph = Glyph.Chat };
            conversation.ActionClicked += b =>
            {
                var m = b.Tag as ChatMessage;
                if (m != null && m.IsDmr && m.State == MessageState.Failed)
                {
                    SendDmrAgain(m);
                }
                else
                {
                    StopMessage(m);
                }
            };
            // What the menu is about is taken when it opens: by the time an
            // item is pressed the conversation may have been shown again (a
            // message acknowledged), and what was pointed at forgotten.
            ContextMenuStrip messageMenu = Menus.Make();
            string toCopy = null;
            ChatMessage toStop = null;
            Menus.Add(messageMenu, "Copy the message", () =>
            {
                if (toCopy != null)
                {
                    CopyText(toCopy);
                }
            });
            ToolStripMenuItem stopItem = Menus.Add(messageMenu, "Stop trying to send it", () => StopMessage(toStop));
            // A text somebody else sent to a talk group or to another station:
            // one to its sender, in that station's own conversation.
            int toWrite = 0;
            ToolStripMenuItem writeItem = Menus.Add(messageMenu, "Send a text to its sender", () =>
            {
                if (toWrite != 0)
                {
                    StartDmrMessageTo(toWrite);
                }
            });
            messageMenu.Opening += (s, e) =>
            {
                Bubble pointed = conversation.Pointed;
                toCopy = (pointed != null) ? pointed.Text : null;
                var message = (pointed != null) ? pointed.Tag as ChatMessage : null;
                toStop = (message != null && message.GoingOut) ? message : null;
                stopItem.Visible = toStop != null;
                toWrite = DmrHasSender(message) ? message.Sender : 0;
                writeItem.Visible = toWrite != 0;
                if (toWrite != 0)
                {
                    writeItem.Text = "Send a text to " + DmrSenderName(toWrite);
                }
                e.Cancel = toCopy == null;
            };
            conversation.ContextMenuStrip = messageMenu;

            var write = new Panel { Dock = DockStyle.Bottom, Height = S(96), BackColor = Theme.Legend };
            TextLabel toLabel = Words.Legend("To");
            TextLabel textLabel = Words.Legend("Message");
            messageLeft = Words.Line("", Theme.Small, Theme.TextMuted);
            messageLeft.AlignRight = true;
            messageTo = new InputBox { Cue = "Callsign", Height = S(44) };
            messageTo.Box.CharacterCasing = CharacterCasing.Upper;
            messageTo.Box.MaxLength = 9;
            messageText = new InputBox { Cue = "Write a message, then press Enter", Height = S(44) };
            messageText.Box.MaxLength = Aprs.MaxMessageText;
            messageText.Box.TextChanged += (s, e) => ShowCharactersLeft();
            messageText.Box.KeyPress += (s, e) =>
            {
                // Characters APRS does not allow in a message: Aprs.CleanText.
                if (!dmrShown && (e.KeyChar == '|' || e.KeyChar == '~' || e.KeyChar == '{'))
                {
                    e.Handled = true;
                }
            };
            messageText.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    SendMessageNow();
                }
            };
            messageTo.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    messageText.Box.Focus();
                }
            };
            messageSend = new FlatButton { Text = "Send", Kind = ButtonKind.Primary, Icon = Glyph.Send, Font = Theme.BodyBold, Height = S(44), Width = S(124) };
            messageSend.Click += (s, e) => SendMessageNow();
            write.Paint += (s, e) => Theme.Hairline(e.Graphics, Theme.LineStrong, 0, 0, write.Width);
            write.Resize += (s, e) =>
            {
                int pad = S(10), labels = S(10), boxes = S(38), labelHeight = S(24);
                // In a narrow window the callsign and the button give room to the message.
                bool narrow = write.Width < S(560);
                messageTo.SetBounds(pad, boxes, narrow ? S(116) : S(150), S(44));
                messageSend.Width = narrow ? S(100) : S(124);
                messageSend.Location = new Point(write.Width - pad - messageSend.Width, boxes);
                int x = messageTo.Right + S(10);
                messageText.SetBounds(x, boxes, Math.Max(S(80), messageSend.Left - S(10) - x), S(44));
                toLabel.SetBounds(pad + S(2), labels, messageTo.Width - S(4), labelHeight);
                textLabel.SetBounds(x + S(2), labels, S(84), labelHeight);
                int leftAt = Math.Max(textLabel.Right + S(4), messageText.Right - S(220));
                messageLeft.SetBounds(leftAt, labels, Math.Max(0, messageText.Right - S(2) - leftAt), labelHeight);
                write.Invalidate(); // the line over it is as wide as the panel
            };
            write.Controls.Add(toLabel);
            write.Controls.Add(textLabel);
            write.Controls.Add(messageLeft);
            write.Controls.Add(messageTo);
            write.Controls.Add(messageText);
            write.Controls.Add(messageSend);
            ApplyMessageKind();

            right.Controls.Add(conversation);
            right.Controls.Add(titleBar);
            right.Controls.Add(write);
            TabOrder(titleBar, conversation, write);

            messagesPage.Controls.Add(right);
            messagesPage.Controls.Add(Gap(DockStyle.Left, S(12)));
            messagesPage.Controls.Add(left);
            TabOrder(left, right);
            conversation.TabStop = false; // read with the mouse; Tab goes on to the boxes to write in
            pageFocus[messagesPage] = conversations;

            // Where Windows gives the wheel to the box being typed in and not
            // to what the pointer is over (older settings), it comes up to the
            // page: the conversation under the pointer still scrolls.
            messagesPage.MouseWheel += (s, e) =>
            {
                if (conversation.ClientRectangle.Contains(conversation.PointToClient(Cursor.Position)))
                {
                    conversation.Wheel(e.Delta);
                }
            };
            return messagesPage;
        }

        // The line over a conversation: who it is with, and at its right the
        // button that deletes it, in one word when the window is narrow.
        private void PlaceConversationTitle()
        {
            Panel bar = conversationTitleBar;
            int right = bar.Width - S(16);
            if (deleteOffered)
            {
                string words = (bar.Width < S(520)) ? "Delete" : "Delete conversation";
                if (deleteConversation.Text != words)
                {
                    deleteConversation.Text = words;
                }
                deleteConversation.FitWidth();
                deleteConversation.Location = new Point(bar.Width - S(8) - deleteConversation.Width, (bar.Height - S(2) - deleteConversation.Height) / 2);
                right = deleteConversation.Left - S(8);
            }
            if (conversationSub.Text.Length > 0)
            {
                // Two lines: the name, and under it the ID and the town.
                int titleHeight = Theme.Heading.Height + S(2), subHeight = Theme.Small.Height + S(2);
                int top = (bar.Height - S(2) - titleHeight - subHeight) / 2;
                conversationTitle.SetBounds(S(16), top, Math.Max(0, right - S(16)), titleHeight);
                conversationSub.SetBounds(S(16), top + titleHeight, Math.Max(0, right - S(16)), subHeight);
                conversationSub.Visible = true;
            }
            else
            {
                conversationTitle.SetBounds(S(16), 0, Math.Max(0, right - S(16)), bar.Height - S(2));
                conversationSub.Visible = false;
            }
            bar.Invalidate(); // the line under it is as wide as the bar
        }

        private string SelectedPeer()
        {
            int row = conversations.SelectedIndex;
            return (row >= 0 && row < peerRows.Count) ? peerRows[row] : null;
        }

        private void ShowCharactersLeft()
        {
            int left = (dmrShown ? DmrText.MaxLetters : Aprs.MaxMessageText) - messageText.Box.TextLength;
            messageLeft.Text = left.ToString(CultureInfo.InvariantCulture) + ((left == 1) ? " letter left" : " letters left");
            messageLeft.ForeColor = (left <= 10) ? Theme.AmberInk : Theme.TextMuted;
        }

        // A conversation row: the callsign over the last thing said, with the
        // time; amber, with a count, when some are new.
        private void PaintConversationRow(Graphics g, Rectangle r, int row, bool picked, bool under)
        {
            if (row < 0 || row >= peerRows.Count)
            {
                return;
            }
            string peer = peerRows[row];
            int n = UnreadFrom(peer);
            List<ChatMessage> with = ShownMessages.With(peer);
            string title = MessagePeerTitle(peer);
            bool group;
            DmrMessages.PeerNumber(peer, out group);
            group = group && dmrShown;
            bool others = dmrShown && peer == DmrMessages.OtherPeer;
            ChatMessage last = (with.Count > 0) ? with[with.Count - 1] : null;

            // Searching: the newest message that has it stands in for the last
            // one, and a tag says how many have it.
            List<ChatMessage> found = MessageSearch.Matching(with, messageFind);
            if (found.Count > 0)
            {
                last = found[found.Count - 1];
            }

            int side = S(38);
            Icons.DrawChip(g, others ? Glyph.Tower : group ? Glyph.Radio : Glyph.Person, (n > 0) ? Tone.Amber : Tone.Blue, new RectangleF(r.X + S(12), r.Y + (r.Height - side) / 2f, side, side));
            int x = r.X + S(12) + side + S(12), right = r.Right - S(12);
            int top = r.Y + S(10), lineHeight = Theme.BodyBold.Height;

            string when = "";
            if (last != null)
            {
                DateTime local = last.WhenUtc.ToLocalTime();
                when = local.ToString((local.Date == DateTime.Now.Date) ? "HH:mm" : "MMM d", CultureInfo.CurrentCulture);
            }
            int whenWidth = Theme.Measure(when, Theme.Small).Width;
            Theme.DrawRight(g, when, Theme.Small, new Rectangle(right - whenWidth - S(2), top, whenWidth + S(2), lineHeight), Theme.TextMuted);
            var callBox = new Rectangle(x, top, Math.Max(0, right - whenWidth - S(10) - x), lineHeight);
            MarkFound(g, title, Theme.BodyBold, callBox);
            Theme.Draw(g, title, Theme.BodyBold, callBox, Theme.Text);

            int tagWidth = 0;
            var second = new Rectangle(x, top + lineHeight + S(1), right - x, Theme.Small.Height + S(4));
            if (n > 0)
            {
                string count = n.ToString(CultureInfo.InvariantCulture) + " new";
                tagWidth = Theme.TagWidth(count);
                Theme.Smooth(g);
                Theme.Tag(g, count, new Rectangle(right - tagWidth, second.Y, tagWidth, second.Height), Theme.Amber, Theme.OnAmber);
                tagWidth += S(8);
            }
            else if (found.Count > 0)
            {
                string count = found.Count.ToString(CultureInfo.InvariantCulture) + " found";
                tagWidth = Theme.TagWidth(count);
                Theme.Smooth(g);
                Theme.Tag(g, count, new Rectangle(right - tagWidth, second.Y, tagWidth, second.Height), Tone.Blue);
                tagWidth += S(8);
            }
            Font font = (n > 0) ? Theme.SmallBold : Theme.Small;
            var previewBox = new Rectangle(second.X, second.Y, Math.Max(0, second.Width - tagWidth), second.Height);
            string said = (last != null && last.Outgoing) ? "You: " : (last != null && (group || others) && last.Sender != 0) ? DmrSenderName(last.Sender) + ": " : "";
            string preview = (last == null) ? "New message" : said + last.Text;
            if (found.Count > 0)
            {
                // Only the message is searched and marked; "You: " stays in front.
                int saidWidth = ChatView.Advance(said, font);
                var textBox = new Rectangle(previewBox.X + saidWidth, previewBox.Y, Math.Max(0, previewBox.Width - saidWidth), previewBox.Height);
                string text = BringIntoView(last.Text, font, textBox.Width);
                MarkFound(g, text, font, textBox);
                preview = said + text;
            }
            Theme.Draw(g, preview, font, previewBox, (n > 0) ? Theme.Text : Theme.TextSoft);
        }

        // A line of the list that would be cut short before the first place
        // the search found: after "...", from a word or two before that
        // place, or from the word it is in, or from the place itself: the
        // first of these that shows it whole.
        private string BringIntoView(string text, Font font, int width)
        {
            List<TextMark> marks = MessageSearch.Marks(text, messageFind);
            // Room is left for the "..." Windows puts at the end of a line cut short.
            int ellipsis = Theme.Measure("\u2026", font).Width + S(12);
            Func<string, bool> fits = line => Theme.Measure(line, font).Width + ellipsis <= width;
            if (marks.Count == 0 || width <= 0 || fits(text.Substring(0, marks[0].End)))
            {
                return text;
            }
            int at = marks[0].Start, end = marks[0].End;
            int wordStart = at;
            while (wordStart > 0 && text[wordStart - 1] != ' ')
            {
                wordStart--;
            }
            int from = wordStart;
            int space = text.IndexOf(' ', Math.Max(0, at - 12));
            if (space >= 0 && space + 1 < wordStart)
            {
                from = space + 1;
            }
            foreach (int option in new[] { from, wordStart, at })
            {
                from = option;
                if (fits("\u2026" + text.Substring(option, end - option)))
                {
                    break;
                }
            }
            return (from == 0) ? text : "\u2026" + text.Substring(from);
        }

        // Behind one line of text drawn at r: a highlighter's mark on each
        // place the search found in it, as far as the line shows.
        private void MarkFound(Graphics g, string text, Font font, Rectangle r)
        {
            List<TextMark> marks = MessageSearch.Marks(text, messageFind);
            if (marks.Count == 0)
            {
                return;
            }
            int height = font.Height;
            int y = r.Y + (r.Height - height) / 2;
            // A line too long for its room ends in "...": no mark under that.
            int right = (Theme.Measure(text, font).Width > r.Width) ? r.Right - Theme.Measure("\u2026", font).Width - S(1) : r.Right;
            Theme.Smooth(g);
            foreach (TextMark m in marks)
            {
                int x0 = r.X + ChatView.Advance(text.Substring(0, m.Start), font);
                int x1 = r.X + ChatView.Advance(text.Substring(0, m.End), font);
                if (x0 >= right - S(4))
                {
                    break; // past the end of what the line shows
                }
                x1 = Math.Min(x1, right);
                Theme.FillRound(g, Theme.Found, new RectangleF(x0 - S(2), y, x1 - x0 + S(4), height), Theme.S(1f));
            }
        }

        private int UnreadFrom(string peer)
        {
            int n = 0;
            foreach (ChatMessage m in unread)
            {
                if (m.IsDmr == dmrShown && string.Equals(m.Peer, peer, StringComparison.OrdinalIgnoreCase))
                {
                    n++;
                }
            }
            return n;
        }

        // The list on the left: every station there is a conversation with, and
        // the one being written to even before its first message.
        private void RefreshConversations()
        {
            if (conversations == null)
            {
                return;
            }
            List<string> peers = ShownMessages.Peers();
            if (currentPeer != null && !peers.Exists(p => string.Equals(p, currentPeer, StringComparison.OrdinalIgnoreCase)))
            {
                peers.Insert(0, currentPeer);
            }
            if (messageFind.Length > 0)
            {
                // Searching: the conversations that have it. The one open
                // stays open on the right whether it has or not.
                // A conversation with a message not yet seen stays too: the
                // sound and the tab have said there is one.
                peers = peers.FindAll(p => MessageSearch.Keeps(MessagePeerTitle(p) + " " + p, ShownMessages.With(p), messageFind) || UnreadFrom(p) > 0);
            }
            conversations.EmptyText = (messageFind.Length == 0) ? "No conversations yet."
                : (MessageSearch.Words(messageFind).Count > 1) ? "No conversation has all of the words \u201C" + messageFind + "\u201D."
                : "No conversation has \u201C" + messageFind + "\u201D in it.";
            fillingConversations = true;
            try
            {
                peerRows.Clear();
                peerRows.AddRange(peers);
                conversations.RowCount = peers.Count;
                conversations.SelectedIndex = (currentPeer == null) ? -1 : peers.FindIndex(p => string.Equals(p, currentPeer, StringComparison.OrdinalIgnoreCase));
                conversations.Reload();
            }
            finally
            {
                fillingConversations = false;
            }
            UpdateMessagesHeader();
        }

        private void ShowConversation(string peer)
        {
            currentPeer = peer;
            if (peer != null)
            {
                messageTo.Text = dmrShown ? DmrToText(peer) : peer;
            }
            FillConversation(true);
            MarkConversationRead();
        }

        // What is in the search box has changed: the list keeps the
        // conversations that have it, and the one open shows where.
        private void OnMessageSearch()
        {
            string find = MessageSearch.Clean(messageSearch.Text);
            if (find == messageFind)
            {
                return;
            }
            messageFind = find;
            RefreshConversations();
            FillConversation(true);
            if (find.Length == 0)
            {
                conversation.ToEnd(); // the search over: back to the newest
            }
        }

        // reveal: searching, the view goes to the newest message found. Only
        // when the search or the conversation has changed: a message arriving
        // must not move the view the person is reading.
        private void FillConversation(bool reveal = false)
        {
            var bubbles = new List<Bubble>();
            if (deleteOffered != (currentPeer != null))
            {
                deleteOffered = currentPeer != null;
                deleteConversation.Visible = deleteOffered;
                PlaceConversationTitle();
            }
            string old = dmrShown ? dmrTextOldFirmware : null;
            if (currentPeer == null)
            {
                SetConversationSub("");
                conversationTitle.Text = old ?? "Pick a conversation on the left, or press New message.";
                conversationTitle.ForeColor = (old != null) ? Theme.AmberInk : Theme.Text;
                conversation.EmptyText = dmrShown ? "DMR text messages you send and receive are shown here." : "Messages you send and receive are shown here.";
                conversation.SetItems(bubbles);
                return;
            }
            List<ChatMessage> list = ShownMessages.With(currentPeer);
            int foundHere = MessageSearch.Matching(list, messageFind).Count;
            string who = MessagePeerTitle(currentPeer);
            string found = (foundHere > 0) ? "  \u00B7  " + foundHere.ToString(CultureInfo.CurrentCulture) + " found" : "";
            conversationTitle.ForeColor = Theme.Text;
            if (dmrShown)
            {
                conversationTitle.Text = who + found;
                SetConversationSub(old ?? MessagePeerSub(currentPeer));
                conversationSub.ForeColor = (old != null) ? Theme.AmberInk : Theme.TextMuted;
            }
            else
            {
                SetConversationSub("");
                conversationTitle.Text = ((list.Count == 0) ? "New message to " + who : "Messages with " + who) + found;
            }
            Bubble newestFound = null;
            conversation.EmptyText = "Nothing said yet. Write the message below, then press Enter.";
            DateTime today = DateTime.Now.Date;
            DateTime day = DateTime.MinValue;
            foreach (ChatMessage m in list)
            {
                DateTime local = m.WhenUtc.ToLocalTime();
                var b = new Bubble
                {
                    Text = m.Text ?? "",
                    Mine = m.Outgoing,
                    Meta = (DmrHasSender(m) ? DmrSaidBy(m) + "  \u00B7  " : "") +
                           local.ToString("HH:mm", CultureInfo.CurrentCulture) + (m.Outgoing ? "  \u00B7  " + m.StateText : ""),
                    Fresh = !m.Outgoing && unread.Contains(m),
                    Action = m.GoingOut ? "Stop trying" : (m.IsDmr && m.Outgoing && m.State == MessageState.Failed) ? "Send again" : null,
                    Tag = m,
                };
                if (MessageSearch.Has(m.Text, messageFind))
                {
                    b.Find = messageFind;
                    newestFound = b;
                }
                if (m.Outgoing && (m.State == MessageState.Failed || m.State == MessageState.Rejected))
                {
                    b.MetaTone = Tone.Red;
                }
                else if (m.Outgoing && m.State == MessageState.Delivered)
                {
                    b.MetaTone = Tone.Green;
                }
                if (local.Date != day)
                {
                    day = local.Date;
                    b.Day = (day == today) ? "Today" : ((day == today.AddDays(-1)) ? "Yesterday" : local.ToString("dddd, MMMM d", CultureInfo.CurrentCulture));
                }
                bubbles.Add(b);
            }
            conversation.SetItems(bubbles);
            if (reveal && newestFound != null)
            {
                conversation.Reveal(newestFound);
            }
        }

        // From the Heard list, a station window or the New message button: a
        // conversation with call, or an empty To box when null.
        private void StartMessageTo(string call)
        {
            ShowPage(messagesPage);
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
            // A search left in the box would leave the station out of the
            // list, and open its conversation at an old message.
            messageSearch.Text = "";
            if (dmrShown && call != null)
            {
                SetMessagesKind(false); // a station heard on APRS is written to on APRS
            }
            string peer = Messenger.CleanAddressee(call);
            if (peer == null)
            {
                currentPeer = null;
                RefreshConversations();
                FillConversation();
                conversationTitle.Text = dmrShown ? "New DMR message: type a callsign, a DMR ID, or TG and a talk group in To, then the message."
                                                  : "New message: type the station's callsign in To, then the message.";
                messageTo.Text = "";
                messageTo.Box.Focus();
                return;
            }
            currentPeer = peer;
            RefreshConversations();
            ShowConversation(peer);
            messageText.Box.Focus();
        }

        // The services answer on APRS: their key is not there on DMR.
        private void PlaceMessageKeys()
        {
            commonServices.Visible = !dmrShown;
            commonServicesGap.Visible = !dmrShown;
            messagesOver.Height = messagesOverHeight + (dmrShown ? 0 : commonServices.Height + commonServicesGap.Height);
        }

        // Common Services: what answers a message on APRS, and examples. Use
        // beside one fills in To and Message here; Send is left to the person.
        private void OpenServices()
        {
            ServiceExample use;
            using (var form = new ServicesForm(AprsServices.All(messenger.Me?.ToString()), scale))
            {
                form.ShowDialog(this);
                use = form.Picked;
            }
            if (use == null)
            {
                return;
            }
            StartMessageTo(use.To);
            messageTo.Text = use.To;
            messageText.Text = use.Text;
            int at = (use.Change != null) ? use.Text.IndexOf(use.Change, StringComparison.Ordinal) : -1;
            messageText.Box.Select((at >= 0) ? at : use.Text.Length, (at >= 0) ? use.Change.Length : 0);
        }

        private void SendMessageNow()
        {
            // Nothing written: nothing happens. (A double-click on Send, or
            // Enter held down, comes here a second time with the box already
            // emptied by the first; that must not say "Not sent".)
            if (messageText.Text.Trim().Length == 0)
            {
                messageText.Box.Focus();
                return;
            }
            string problem;
            ChatMessage m;
            if (dmrShown)
            {
                List<int> ids;
                if (dmrMessages.ResolveTo(messageTo.Text, out problem, out ids) == null)
                {
                    if (ids != null)
                    {
                        DmrPickFrom(ids);
                    }
                    else
                    {
                        MessageBox.Show(this, problem, "Not sent", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }
                m = dmrMessages.Send(messageTo.Text, messageText.Text, out problem);
            }
            else
            {
                m = messenger.Send(messageTo.Text, messageText.Text, out problem);
            }
            if (m == null)
            {
                MessageBox.Show(this, problem, "Not sent", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            AddDetail((m.IsDmr ? "DMR text " : "Message ") + m.Id + " to " + m.Peer + ": " + m.Text);
            messageText.Text = "";
            currentPeer = m.Peer;
            RefreshConversations();
            FillConversation();
            messageText.Box.Focus();
        }

        // No more tries for a message still going out: the button under it,
        // or its right-click menu.
        private void StopMessage(ChatMessage m)
        {
            if (m == null)
            {
                return;
            }
            // The button goes with the stop. If it had the keyboard, the
            // conversation takes it (ChatView): not the box to write in, where
            // an Enter still held down would send whatever is written there.
            if (m.IsDmr ? dmrMessages.Stop(m) : messenger.Stop(m))
            {
                AddDetail((m.IsDmr ? "DMR text " : "Message ") + m.Id + " to " + m.Peer + " stopped by you: it is not sent again.");
            }
        }

        // Asks, then deletes: the button over the conversation, a right-click
        // on its row, the Delete key.
        private void AskDeleteConversation(string peer)
        {
            if (peer == null)
            {
                return;
            }
            List<ChatMessage> with = ShownMessages.With(peer);
            string who = MessagePeerTitle(peer);
            if (with.Count > 0)
            {
                string text = ((dmrShown && peer == DmrMessages.OtherPeer) ? "Delete the texts heard between other stations?" : "Delete the conversation with " + who + "?") + "\r\n\r\n" +
                    ((with.Count == 1) ? "Its one message is" : "Its " + with.Count.ToString(CultureInfo.CurrentCulture) + " messages are") +
                    " removed from the Messages page and cannot be brought back.";
                if (with.Exists(m => m.GoingOut))
                {
                    text += "\r\n\r\nA message to " + who + " is still being sent. It will be stopped.";
                }
                if (MessageBox.Show(this, text, "Delete conversation", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    return;
                }
            }
            DeleteConversationNow(peer, with);
        }

        // asked: the messages the question was about. One that arrived from
        // that station while the question was open is not among them: it
        // stays, and so does the conversation, with that message new in it.
        // Null: all of them.
        private void DeleteConversationNow(string peer, List<ChatMessage> asked)
        {
            bool fromButton = deleteConversation.Focused;
            int removed = ShownMessages.Remove(peer, asked);
            var left = new HashSet<ChatMessage>(ShownMessages.With(peer));
            unread.RemoveWhere(m => m.IsDmr == dmrShown && string.Equals(m.Peer, peer, StringComparison.OrdinalIgnoreCase) && !left.Contains(m));
            if (removed > 0)
            {
                AddDetail("Conversation with " + MessagePeerTitle(peer) + " deleted: " + Count(removed, "message", "messages") + "." +
                    ((left.Count > 0) ? " " + Count(left.Count, "message", "messages") + " that came in meanwhile " + ((left.Count == 1) ? "is" : "are") + " kept." : ""));
                SaveMessages();
            }
            if (left.Count == 0 && string.Equals(currentPeer, peer, StringComparison.OrdinalIgnoreCase))
            {
                currentPeer = null;
                if (string.Equals(messageTo.Text.Trim(), peer, StringComparison.OrdinalIgnoreCase) || (dmrShown && messageTo.Text.Trim() == DmrToText(peer)))
                {
                    messageTo.Text = "";
                }
            }
            RefreshConversations();
            FillConversation();
            MarkConversationRead();
            if (fromButton && currentPeer == null)
            {
                conversations.Focus(); // the button that had the keyboard is hidden now
            }
        }

        private void OnMessageChanged(ChatMessage m)
        {
            SaveMessages();
            if (m.IsDmr != dmrShown)
            {
                return; // the other kind's list is not on show
            }
            RefreshConversations();
            if (currentPeer != null && string.Equals(m.Peer, currentPeer, StringComparison.OrdinalIgnoreCase))
            {
                FillConversation();
            }
        }

        private void OnMessageArrived(ChatMessage m)
        {
            AddDetail((m.IsDmr ? "DMR text from " : "Message from ") + m.Peer + ": " + m.Text);
            unread.Add(m);
            bool front = Form.ActiveForm == this;
            if (m.IsDmr != dmrShown)
            {
                // The other kind: the page stays as it is; its key's number goes up.
                UpdateMessagesHeader();
                if (settings.SoundOnMessage)
                {
                    SystemSounds.Exclamation.Play();
                }
                if (settings.FlashOnMessage && !front)
                {
                    NativeMethods.Flash(this);
                }
                return;
            }
            if (currentPeer == null && messageTo.Text.Trim().Length == 0 && messageText.Box.TextLength == 0)
            {
                // Nothing picked and nothing being written: show this one, ready for a reply.
                currentPeer = m.Peer;
                messageTo.Text = m.IsDmr ? DmrToText(m.Peer) : m.Peer;
            }
            RefreshConversations();
            if (currentPeer != null && string.Equals(m.Peer, currentPeer, StringComparison.OrdinalIgnoreCase))
            {
                FillConversation();
            }
            MarkConversationRead();
            if (settings.SoundOnMessage)
            {
                SystemSounds.Exclamation.Play();
            }
            if (settings.FlashOnMessage && !front)
            {
                NativeMethods.Flash(this);
            }
            RefreshHeard();
        }

        // The conversation on the screen has been seen: when the page is
        // showing and the window is in front.
        private void MarkConversationRead()
        {
            if (currentPeer == null || currentPage != messagesPage || Form.ActiveForm != this || WindowState == FormWindowState.Minimized)
            {
                return;
            }
            int before = unread.Count;
            unread.RemoveWhere(m => m.IsDmr == dmrShown && string.Equals(m.Peer, currentPeer, StringComparison.OrdinalIgnoreCase));
            if (unread.Count != before)
            {
                conversations.Invalidate();
                FillConversation();
                UpdateMessagesHeader();
            }
        }

        private void UpdateMessagesHeader()
        {
            if (messagesPage == null)
            {
                return;
            }
            SetBadge(messagesPage, (unread.Count > 0) ? unread.Count.ToString(CultureInfo.InvariantCulture) + " new" : "", Tone.Amber);
            UpdateKindKeys();
        }

        private void SetConversationSub(string text)
        {
            if (conversationSub.Text != text)
            {
                conversationSub.Text = text;
                PlaceConversationTitle();
            }
        }

        private void SaveMessagesCsv()
        {
            var list = new List<ChatMessage>(ShownMessages.All);
            list.Sort((a, b) => a.WhenUtc.CompareTo(b.WhenUtc));
            bool dmr = dmrShown;
            SaveCsv(dmr ? "DMR messages" : "APRS messages", "all " + Count(list.Count, "message", "messages"), () => Csv.Messages(list, dmr));
        }
    }
}
