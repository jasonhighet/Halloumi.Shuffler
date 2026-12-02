using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Halloumi.Common.Windows.Helpers;
using Halloumi.Shuffler.AudioEngine.Loops;
using Halloumi.Shuffler.AudioLibrary.LoopSamples;
using Button = Halloumi.Common.Windows.Controls.Button;
using Label = Halloumi.Common.Windows.Controls.Label;
using Panel = Halloumi.Common.Windows.Controls.Panel;

namespace Halloumi.Shuffler.Forms
{
    /// <summary>
    ///     The slots strip (docs/loop-stems.md, "Loop slots (step 4)"): the track's four loop slots. Use Selected
    ///     puts the loop chosen in the list into a slot and renders it over the whole track; the slot is saved
    ///     straight away. Listen auditions it, Remove empties it, Re-render renders it again (after the beat map
    ///     changes; Re-render Out of Date does every slot that needs it), and Extra slots can be moved a semitone
    ///     at a time. Rendering closes and reopens the track's renders, so loops brought in on the dub area drop out.
    /// </summary>
    public sealed partial class FrmFindLoops
    {
        private readonly Dictionary<LoopSlotType, SlotBox> _slotBoxes = new Dictionary<LoopSlotType, SlotBox>();
        private Dictionary<LoopSlotType, LoopSlot> _slots = new Dictionary<LoopSlotType, LoopSlot>();
        private readonly HashSet<LoopSlotType> _renderingSlots = new HashSet<LoopSlotType>();

        private Control BuildSlots()
        {
            var panel = new Panel { Dock = DockStyle.Bottom, Height = 178, Padding = new Padding(10, 6, 10, 0) };
            var row = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                BackColor = Color.Transparent
            };
            panel.Controls.Add(row);

            foreach (var type in LoopSlots.AllTypes)
            {
                var box = new SlotBox(type);
                box.Use.Click += (sender, e) => UseSelected(type);
                box.Listen.Click += (sender, e) => ListenToSlot(type);
                box.Remove.Click += (sender, e) => RemoveSlot(type);
                box.Rerender.Click += (sender, e) => RerenderSlot(type);
                box.Down.Click += (sender, e) => TransposeSlot(type, -1);
                box.Up.Click += (sender, e) => TransposeSlot(type, 1);
                _slotBoxes[type] = box;
                row.Controls.Add(box);
            }

            // right-click a loop in the list: Use for Perc 1...
            var menu = new ContextMenuStrip();
            foreach (var type in LoopSlots.AllTypes)
            {
                var slotType = type;
                menu.Items.Add("Use for " + LoopSlots.NameOf(type), null, (sender, e) => UseSelected(slotType));
            }
            _lstLoops.ContextMenuStrip = menu;

            // the beat map may have been edited in Shuffler Details meanwhile
            Activated += (sender, e) =>
            {
                ReadMap();
                UpdateSlotBoxes();
            };

            return panel;
        }

        private void RefreshSlots()
        {
            _slots = _application.GetLoopSlots(_trackFile);
            UpdateSlotBoxes();
        }

        private void UpdateSlotBoxes()
        {
            if (_slotBoxes.Count == 0) return;
            var map = _map;

            foreach (var type in LoopSlots.AllTypes)
            {
                var box = _slotBoxes[type];
                LoopSlot slot;
                _slots.TryGetValue(type, out slot);
                var rendering = _renderingSlots.Contains(type);

                if (slot == null)
                {
                    box.LoopName.Text = "Empty";
                    box.Info.Text = "";
                }
                else
                {
                    box.LoopName.Text = System.IO.Path.GetFileName(slot.File);
                    var problem = rendering ? "rendering..." : map == null ? "" : _application.GetLoopSlotRenderProblem(_trackFile, slot, map);
                    box.Info.Text = slot.Bars + " bar" + (slot.Bars == 1 ? "" : "s") +
                                    (slot.Semitones != 0 ? "  ·  " + (slot.Semitones > 0 ? "+" : "") + slot.Semitones + " st" : "") +
                                    "  ·  " + (problem == "" ? "ready" : rendering ? problem : "⚠ " + problem);
                }

                box.Use.Enabled = !rendering;
                box.Listen.Enabled = slot != null && !rendering;
                box.Remove.Enabled = slot != null && !rendering;
                box.Rerender.Enabled = slot != null && !rendering;
                box.Down.Enabled = box.Up.Enabled = slot != null && !rendering;
            }

            _btnRerenderAll.Enabled = _renderingSlots.Count == 0 && OutOfDateSlots().Count > 0;
        }

        /// <summary>The slots whose render is missing or was made against an older beat map.</summary>
        private List<LoopSlot> OutOfDateSlots()
        {
            if (_map == null) return new List<LoopSlot>();
            return _slots.Values.OrderBy(x => x.Type)
                .Where(x => _application.GetLoopSlotRenderProblem(_trackFile, x, _map) != "")
                .ToList();
        }

        /// <summary>Renders every out-of-date slot again against the saved beat map, one after another.</summary>
        private void RerenderOutOfDate()
        {
            var queue = new Queue<LoopSlot>(OutOfDateSlots().Select(x => x.Clone()));
            Action next = null;
            next = () =>
            {
                if (queue.Count > 0 && !IsDisposed) RenderSlot(queue.Dequeue(), next);
            };
            next();
        }

        /// <summary>The loop selected in the list goes into a slot, and is rendered over the whole track.</summary>
        private void UseSelected(LoopSlotType type)
        {
            var sample = Selected;
            if (sample == null)
            {
                _lblStatus.Text = "Choose a loop in the list first.";
                return;
            }

            LoopSlot current;
            if (_slots.TryGetValue(type, out current) &&
                !string.Equals(current.File, sample.FilePath, StringComparison.OrdinalIgnoreCase) &&
                !MessageBoxHelper.Confirm("Replace " + System.IO.Path.GetFileName(current.File) + " in " + LoopSlots.NameOf(type) + "?"))
                return;

            var source = SourceFor(sample);
            var slot = new LoopSlot(type)
            {
                File = source.File,
                Bars = source.Bars,
                Bpm = source.Bpm,
                StartBar = 0,
                Semitones = (int) Math.Round(source.Semitones),
                Level = current?.Level ?? LoopSlot.DefaultLevel
            };
            RenderSlot(slot);
        }

        private void RerenderSlot(LoopSlotType type)
        {
            LoopSlot slot;
            if (_slots.TryGetValue(type, out slot)) RenderSlot(slot.Clone());
        }

        private void TransposeSlot(LoopSlotType type, int semitones)
        {
            LoopSlot slot;
            if (!_slots.TryGetValue(type, out slot)) return;
            var changed = slot.Clone();
            changed.Semitones = Math.Max(-12, Math.Min(12, slot.Semitones + semitones));
            RenderSlot(changed);
        }

        private void RemoveSlot(LoopSlotType type)
        {
            LoopSlot slot;
            if (!_slots.TryGetValue(type, out slot)) return;
            if (!MessageBoxHelper.Confirm("Take " + System.IO.Path.GetFileName(slot.File) + " out of " + LoopSlots.NameOf(type) + "?")) return;

            _application.SaveLoopSlot(_trackFile, type, null);
            _slots.Remove(type);
            UpdateSlotBoxes();
            _lblStatus.Text = LoopSlots.NameOf(type) + " emptied.";
        }

        /// <summary>Auditions a slot's loop as it's set (bars, transpose), on the next bar.</summary>
        private void ListenToSlot(LoopSlotType type)
        {
            LoopSlot slot;
            if (_slots.TryGetValue(type, out slot)) StartLoop(slot.ToSource());
        }

        /// <summary>Renders a slot over the whole track, off the UI thread; saves it when that's done, then <paramref name="then" />.</summary>
        private void RenderSlot(LoopSlot slot, Action then = null)
        {
            var map = _map;
            if (map == null)
            {
                _lblStatus.Text = NoMapText;
                return;
            }

            var type = slot.Type;
            var mapCopy = map.Clone();
            _renderingSlots.Add(type);
            UpdateSlotBoxes();
            _lblStatus.Text = "Rendering " + System.IO.Path.GetFileName(slot.File) + " for " + slot.Name + "...";

            // a loaded copy of the track (a deck, or this window's audition) holds its renders open
            _application.ReleaseLoopRenders(_trackFile);

            Task.Run(() => _application.RenderLoopSlot(_trackFile, slot, mapCopy)).ContinueWith(task =>
            {
                // saved (or the renders reopened) even if the window has closed meanwhile
                var failed = task.Exception != null;
                if (failed) _application.ReloadLoopRenders(_trackFile);
                else _application.SaveLoopSlot(_trackFile, type, slot);

                if (IsDisposed) return;
                _renderingSlots.Remove(type);
                if (failed)
                {
                    _lblStatus.Text = slot.Name + ": " + task.Exception.GetBaseException().Message;
                }
                else
                {
                    _slots[type] = slot;
                    _lblStatus.Text = System.IO.Path.GetFileName(slot.File) + " is in " + slot.Name + ".";
                }
                UpdateSlotBoxes();
                if (!failed) then?.Invoke();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>One slot's box: its name, the loop in it, how it's set, and its buttons.</summary>
        private sealed class SlotBox : Panel
        {
            public SlotBox(LoopSlotType type)
            {
                Size = new Size(268, 166);
                Margin = new Padding(0, 0, 8, 0);
                Padding = new Padding(8, 6, 8, 6);

                var title = new Label { Text = LoopSlots.NameOf(type), AutoSize = true, Location = new Point(8, 4) };
                title.Font = new Font(Font.FontFamily, 11F, FontStyle.Bold);
                LoopName = new Label { Text = "Empty", AutoSize = false, Location = new Point(8, 30), Size = new Size(252, 22) };
                Info = new Label { Text = "", AutoSize = false, Location = new Point(8, 52), Size = new Size(252, 22) };

                Use = NewButton("Use Selected", 8, 80, 120);
                Listen = NewButton("Listen", 132, 80, 62);
                Remove = NewButton("Remove", 198, 80, 62);
                Rerender = NewButton("Re-render", 8, 122, 120);
                Down = NewButton("−1 st", 132, 122, 62);
                Up = NewButton("+1 st", 198, 122, 62);

                // percussion is atonal: no transposing
                var percussion = type == LoopSlotType.Perc1 || type == LoopSlotType.Perc2;
                Down.Visible = Up.Visible = !percussion;

                Controls.AddRange(new Control[] { title, LoopName, Info, Use, Listen, Remove, Rerender, Down, Up });
            }

            public Label LoopName { get; }

            public Label Info { get; }

            public Button Use { get; }

            public Button Listen { get; }

            public Button Remove { get; }

            public Button Rerender { get; }

            public Button Down { get; }

            public Button Up { get; }

            private static Button NewButton(string text, int x, int y, int width)
            {
                return new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 38) };
            }
        }
    }
}
