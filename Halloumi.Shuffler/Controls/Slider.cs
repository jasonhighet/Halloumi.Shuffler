using System;
using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using ComponentFactory.Krypton.Toolkit;
using Halloumi.Common.Windows.Controls;
using Halloumi.Common.Windows.Helpers;

namespace Halloumi.Shuffler.Controls
{
    public class Slider : MediaSlider.MediaSlider
    {
        #region Events

        /// <summary>
        /// Occurs after the user slides the slider with the mouse
        /// </summary>
        public event EventHandler Slid;

        #endregion

        #region Constructors

        /// <summary>
        /// Initializes a new instance of the Slider class.
        /// </summary>
        public Slider()
            : base()
        {
            Style = PanelStyle.Custom;

            MouseDown += new MouseEventHandler(Slider_MouseDown);
            MouseUp += new MouseEventHandler(Slider_MouseUp);
            MouseWheel += new MouseEventHandler(Slider_MouseWheel);
            KeyUp += new KeyEventHandler(Slider_KeyUp);
            Resize += new EventHandler(Slider_Resize);
            base.ResizeRedraw = true;

            SetThemeState();
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Sets the state of the control based on the current theme.
        /// </summary>
        private void SetThemeState()
        {
            if (DesignMode || LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;

            var palette = KryptonHelper.GetCurrentPalette();
            base.TrackProgressColor = KryptonManager.GetPaletteForMode(palette).GetBackColor1(PaletteBackStyle.ButtonStandalone, PaletteState.Pressed);
            base.TrackBorderColor = KryptonHelper.GetBorderColor();
            base.ButtonBorderColor = KryptonHelper.GetBorderColor();
            SetBackgroundColour();
            Invalidate();
        }

        /// <summary>
        /// Raises the slid event.
        /// </summary>
        private void RaiseSlidEvent()
        {
            _raisingSlidEvent = true;
            if (Slid != null) Slid(this, EventArgs.Empty);
            _raisingSlidEvent = false;
        }

        private bool _raisingSlidEvent = false;

        /// <summary>
        /// Sets the background colour.
        /// </summary>
        private void SetBackgroundColour()
        {
            if (Style == PanelStyle.Custom)
            {
                base.BackColor = _backColor;
            }
            else
            {
                base.BackColor = KryptonHelper.GetPanelColor(Style);
            }
            Invalidate();
        }

        #endregion

        #region Properties

        /// <summary>
        /// Set to true while the user is sliding the slider
        /// </summary>
        private bool _slidingWithMouse = false;

        /// <summary>
        /// Gets or sets the dock.
        /// </summary>
        [Browsable(true)]
        public new DockStyle Dock
        {
            get { return base.Dock; }
            set
            {
                base.Dock = value;
                Width = Width;
                Invalidate();
            }
        }

        /// <summary>
        /// Gets or sets the value.
        /// </summary>
        public new int Value
        {
            get
            {
                return _value;
            }
            set
            {
                if (_raisingSlidEvent) return;
                _value = value;
                if (!_slidingWithMouse)
                {
                    try
                    {
                        base.Value = value;
                    }
                    catch { }
                }
            }
        }

        private int _value = 0;

        /// <summary>
        /// Gets or sets the color of the track progress.
        /// </summary>
        [Browsable(false)]
        public new Color TrackProgressColor
        {
            get { return base.TrackProgressColor; }
            set { }
        }

        /// <summary>
        /// Gets or sets the color of the track border.
        /// </summary>
        [Browsable(false)]
        public new Color TrackBorderColor
        {
            get { return base.TrackBorderColor; }
            set { }
        }

        /// <summary>
        /// Gets or sets the color of the button border.
        /// </summary>
        [Browsable(false)]
        public new Color ButtonBorderColor
        {
            get { return base.ButtonBorderColor; }
            set { }
        }

        /// <summary>
        /// Gets or sets the background color of the control
        /// </summary>
        public new Color BackColor
        {
            get
            {
                return _backColor;
            }
            set
            {
                _backColor = value;
                SetBackgroundColour();
                if (DesignMode) Invalidate();
            }
        }

        private Color _backColor = SystemColors.Control;

        [Browsable(false)]
        public new bool ResizeRedraw
        {
            get { return base.ResizeRedraw; }
            set { }
        }

        /// <summary>
        /// Gets or sets the style.
        /// </summary>
        [DefaultValue(PanelStyle.Custom)]
        [Category("Apperance")]
        [Description("The display style of the panel")]
        public PanelStyle Style
        {
            get { return _style; }
            set
            {
                _style = value;
                SetBackgroundColour();
                if (DesignMode) Invalidate();
            }
        }

        private PanelStyle _style = PanelStyle.Custom;

        [Browsable(false)]
        public Image BackGroundImage
        {
            get { return null; }
            set { }
        }

        #endregion

        #region Event Handler

        /// <summary>
        /// Handles the MouseUp event of the Slider control.
        /// </summary>
        private void Slider_MouseUp(object sender, MouseEventArgs e)
        {
            Value = base.Value;
            RaiseSlidEvent();
            _slidingWithMouse = false;
        }

        /// <summary>
        /// Handles the MouseDown event of the Slider control.
        /// </summary>
        private void Slider_MouseDown(object sender, MouseEventArgs e)
        {
            _slidingWithMouse = true;
        }

        /// <summary>
        /// Clicking the track jumps the knob to the click, instead of MediaSlider's
        /// step-by-LargeChange. The knob is then under the pointer, so the base
        /// control treats the press as a grab and a drag carries on from there.
        /// </summary>
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Orientation == Orientation.Horizontal)
                JumpToPointer(e.X);

            base.OnMouseDown(e);
        }

        private static readonly MethodInfo ValueFromPosMethod = typeof(MediaSlider.MediaSlider)
            .GetMethod("ValueFromPos", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly MethodInfo TrackRectangleMethod = typeof(MediaSlider.MediaSlider)
            .GetMethod("GetTrackRectangle", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly MethodInfo ButtonRectangleMethod = typeof(MediaSlider.MediaSlider)
            .GetMethod("GetButtonRectangle", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly FieldInfo ScrolledField = typeof(MediaSlider.MediaSlider)
            .GetField("Scrolled", BindingFlags.NonPublic | BindingFlags.Instance);

        private void JumpToPointer(int x)
        {
            if (ValueFromPosMethod == null || TrackRectangleMethod == null || ButtonRectangleMethod == null)
                return;

            try
            {
                var button = (Rectangle)ButtonRectangleMethod.Invoke(this, null);
                if (x >= button.Left && x <= button.Right) return; // on the knob: a normal grab

                // MediaSlider measures positions as the knob's left edge from the track's start
                var track = (Rectangle)TrackRectangleMethod.Invoke(this, null);
                var position = x - track.Left - button.Width / 2.0;
                position = Math.Max(0, Math.Min(position, track.Width - button.Width));

                var value = (int)ValueFromPosMethod.Invoke(this, new object[] { position });
                value = Math.Max(Minimum, Math.Min(Maximum, value));
                if (value == base.Value) return;
                base.Value = value;

                // setting Value doesn't raise Scrolled, which the volume sliders listen to
                var scrolled = ScrolledField?.GetValue(this) as Delegate;
                scrolled?.DynamicInvoke(this, EventArgs.Empty);
            }
            catch
            {
                // leave MediaSlider's own click behaviour in place
            }
        }

        /// <summary>
        /// Handles the MouseWheel event of the Slider control.
        /// </summary>
        private void Slider_MouseWheel(object sender, MouseEventArgs e)
        {
            Slider_MouseUp(this, e);
        }

        /// <summary>
        /// Handles the KeyUp event of the Slider control.
        /// </summary>
        private void Slider_KeyUp(object sender, KeyEventArgs e)
        {
            Slider_MouseUp(this, null);
        }

        /// <summary>
        /// Handles the GlobalPaletteChanged event of the KryptonManager control.
        /// </summary>
        private void KryptonManager_GlobalPaletteChanged(object sender, EventArgs e)
        {
        }

        /// <summary>
        /// Handles the Resize event of the Slider control.
        /// </summary>
        private void Slider_Resize(object sender, EventArgs e)
        {
            SetThemeState();
        }

        /// <summary>
        /// Raises the Resize event.
        /// </summary>
        protected override void OnResize(EventArgs e)
        {
            try { base.OnResize(e); }
            catch { }
        }

        public int ScrollValue
        {
            get { return base.Value; }
        }

        #endregion
    }
}