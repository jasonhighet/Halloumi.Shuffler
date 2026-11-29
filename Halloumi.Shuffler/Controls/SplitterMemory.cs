using System;
using System.Windows.Forms;
using ComponentFactory.Krypton.Toolkit;

namespace Halloumi.Shuffler.Controls
{
    /// <summary>
    ///     Remembers where a splitter was dragged to, by name, in the settings (through ShufflerApplication).
    ///     <list type="bullet">
    ///         <item>Only a drag saves. The SplitterMoving event is raised only while the mouse drags the splitter
    ///             (WinForms and Krypton alike), so a move caused by the window resizing never counts.</item>
    ///         <item>The saved position is put back whenever the splitter changes size. A splitter stretches its
    ///             panels in proportion when it's resized, and the views are laid out at their design size before
    ///             the window opens full size, so a position applied once at start-up would be stretched.</item>
    ///         <item>Until it's dragged, the splitter sits at a fraction of its length.</item>
    ///     </list>
    /// </summary>
    public sealed class SplitterMemory
    {
        private readonly ShufflerApplication _application;
        private readonly Control _splitter;
        private readonly string _name;
        private readonly double _defaultFraction;
        private readonly Func<int> _getDistance;
        private readonly Action<int> _setDistance;
        private readonly Func<Orientation> _orientation;
        private readonly Func<int> _panel1MinSize;
        private readonly Func<int> _panel2MinSize;
        private readonly Func<int> _splitterWidth;
        private bool _dragged;
        private bool _applying;

        private SplitterMemory(ShufflerApplication application, Control splitter, string name, double defaultFraction,
            Func<int> getDistance, Action<int> setDistance, Func<Orientation> orientation,
            Func<int> panel1MinSize, Func<int> panel2MinSize, Func<int> splitterWidth)
        {
            _application = application;
            _splitter = splitter;
            _name = name;
            _defaultFraction = defaultFraction;
            _getDistance = getDistance;
            _setDistance = setDistance;
            _orientation = orientation;
            _panel1MinSize = panel1MinSize;
            _panel2MinSize = panel2MinSize;
            _splitterWidth = splitterWidth;
        }

        /// <summary>
        ///     Puts the splitter where it was last dragged to, and remembers it from now on. Call once, after
        ///     the application is set.
        /// </summary>
        /// <param name="name">The splitter's key in the settings, e.g. "Mixer.Waveform".</param>
        /// <param name="defaultFraction">Where it sits until it's dragged, as a fraction of its width (or height).</param>
        public static void Remember(ShufflerApplication application, KryptonSplitContainer splitter, string name,
            double defaultFraction)
        {
            var memory = new SplitterMemory(application, splitter, name, defaultFraction,
                () => splitter.SplitterDistance, d => splitter.SplitterDistance = d, () => splitter.Orientation,
                () => splitter.Panel1MinSize, () => splitter.Panel2MinSize, () => splitter.SplitterWidth);
            splitter.SplitterMoving += (s, e) => memory._dragged = true;
            splitter.SplitterMoved += (s, e) => memory.Save();
            splitter.SizeChanged += (s, e) => memory.Apply();
            memory.Apply();
        }

        /// <inheritdoc cref="Remember(ShufflerApplication, KryptonSplitContainer, string, double)" />
        public static void Remember(ShufflerApplication application, SplitContainer splitter, string name,
            double defaultFraction)
        {
            var memory = new SplitterMemory(application, splitter, name, defaultFraction,
                () => splitter.SplitterDistance, d => splitter.SplitterDistance = d, () => splitter.Orientation,
                () => splitter.Panel1MinSize, () => splitter.Panel2MinSize, () => splitter.SplitterWidth);
            splitter.SplitterMoving += (s, e) => memory._dragged = true;
            splitter.SplitterMoved += (s, e) => memory.Save();
            splitter.SizeChanged += (s, e) => memory.Apply();
            memory.Apply();
        }

        private void Apply()
        {
            if (_applying || _application == null) return;

            var length = _orientation() == Orientation.Vertical ? _splitter.Width : _splitter.Height;
            var max = length - _panel2MinSize() - _splitterWidth();
            if (max < _panel1MinSize()) return; // not laid out yet

            var distance = _application.GetSplitterPosition(_name);
            if (distance <= 0) distance = (int)(length * _defaultFraction);
            distance = Math.Max(_panel1MinSize(), Math.Min(distance, max));
            if (distance == _getDistance()) return;

            _applying = true;
            try
            {
                _setDistance(distance);
            }
            finally
            {
                _applying = false;
            }
        }

        private void Save()
        {
            if (!_dragged || _application == null) return;
            _dragged = false;
            _application.SetSplitterPosition(_name, _getDistance());
        }
    }
}
