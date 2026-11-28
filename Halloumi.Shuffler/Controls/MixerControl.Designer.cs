namespace Halloumi.Shuffler.Controls
{
    partial class MixerControl
    {
        /// <summary> 
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary> 
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Component Designer generated code

        /// <summary> 
        /// Required method for Designer support - do not modify 
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.pnlBackground = new Halloumi.Common.Windows.Controls.Panel();
            this.spllLeftRight = new ComponentFactory.Krypton.Toolkit.KryptonSplitContainer();
            this.trackMixerControl = new Halloumi.Shuffler.Controls.TrackMixerControl();
            this.stemsControl = new Halloumi.Shuffler.Controls.StemsControl();
            this.SamplerControl = new Halloumi.Shuffler.Controls.SamplerControl();
            this.mixOverviewControl = new Halloumi.Shuffler.Controls.MixOverviewControl();
            this.spltTopBottom = new ComponentFactory.Krypton.Toolkit.KryptonSplitContainer();
            this.pnlBackground.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.spltTopBottom)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.spltTopBottom.Panel1)).BeginInit();
            this.spltTopBottom.Panel1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.spltTopBottom.Panel2)).BeginInit();
            this.spltTopBottom.Panel2.SuspendLayout();
            this.spltTopBottom.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.spllLeftRight)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.spllLeftRight.Panel1)).BeginInit();
            this.spllLeftRight.Panel1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.spllLeftRight.Panel2)).BeginInit();
            this.spllLeftRight.Panel2.SuspendLayout();
            this.spllLeftRight.SuspendLayout();
            this.SuspendLayout();
            // 
            // pnlBackground
            // 
            this.pnlBackground.BackColor = System.Drawing.SystemColors.Control;
            this.pnlBackground.Controls.Add(this.spltTopBottom);
            this.pnlBackground.Dock = System.Windows.Forms.DockStyle.Fill;
            this.pnlBackground.Location = new System.Drawing.Point(0, 0);
            this.pnlBackground.Margin = new System.Windows.Forms.Padding(4);
            this.pnlBackground.Name = "pnlBackground";
            this.pnlBackground.Padding = new System.Windows.Forms.Padding(6);
            this.pnlBackground.Size = new System.Drawing.Size(1287, 676);
            this.pnlBackground.Style = Halloumi.Common.Windows.Controls.PanelStyle.Content;
            this.pnlBackground.TabIndex = 11;
            // 
            // spltTopBottom
            // 
            this.spltTopBottom.Cursor = System.Windows.Forms.Cursors.Default;
            this.spltTopBottom.Dock = System.Windows.Forms.DockStyle.Fill;
            this.spltTopBottom.Location = new System.Drawing.Point(6, 6);
            this.spltTopBottom.Name = "spltTopBottom";
            this.spltTopBottom.Orientation = System.Windows.Forms.Orientation.Horizontal;
            // 
            // spltTopBottom.Panel1
            // 
            this.spltTopBottom.Panel1.Controls.Add(this.mixOverviewControl);
            this.spltTopBottom.Panel1MinSize = 80;
            // 
            // spltTopBottom.Panel2
            // 
            this.spltTopBottom.Panel2.Controls.Add(this.spllLeftRight);
            this.spltTopBottom.Panel2MinSize = 200;
            this.spltTopBottom.Size = new System.Drawing.Size(1275, 664);
            this.spltTopBottom.SplitterDistance = 180;
            this.spltTopBottom.TabIndex = 6;
            // 
            // mixOverviewControl
            // 
            this.mixOverviewControl.Dock = System.Windows.Forms.DockStyle.Fill;
            this.mixOverviewControl.Location = new System.Drawing.Point(0, 0);
            this.mixOverviewControl.Name = "mixOverviewControl";
            this.mixOverviewControl.Size = new System.Drawing.Size(1275, 180);
            this.mixOverviewControl.TabIndex = 0;
            // 
            // spllLeftRight
            // 
            this.spllLeftRight.Cursor = System.Windows.Forms.Cursors.Default;
            this.spllLeftRight.Dock = System.Windows.Forms.DockStyle.Fill;
            this.spllLeftRight.Location = new System.Drawing.Point(0, 0);
            this.spllLeftRight.Margin = new System.Windows.Forms.Padding(4);
            this.spllLeftRight.Name = "spllLeftRight";
            // 
            // spllLeftRight.Panel1
            // 
            this.spllLeftRight.Panel1.Controls.Add(this.trackMixerControl);
            this.spllLeftRight.Panel1.Controls.Add(this.stemsControl);
            // 
            // spllLeftRight.Panel2
            // 
            this.spllLeftRight.Panel2.Controls.Add(this.SamplerControl);
            this.spllLeftRight.Size = new System.Drawing.Size(1275, 479);
            this.spllLeftRight.SplitterDistance = 622;
            this.spllLeftRight.TabIndex = 5;
            // 
            // trackMixerControl
            // 
            this.trackMixerControl.Dock = System.Windows.Forms.DockStyle.Fill;
            this.trackMixerControl.Location = new System.Drawing.Point(0, 0);
            this.trackMixerControl.Margin = new System.Windows.Forms.Padding(5);
            this.trackMixerControl.Name = "trackMixerControl";
            this.trackMixerControl.Size = new System.Drawing.Size(622, 664);
            this.trackMixerControl.TabIndex = 0;
            // 
            // stemsControl
            // 
            this.stemsControl.Dock = System.Windows.Forms.DockStyle.Top;
            this.stemsControl.Location = new System.Drawing.Point(0, 0);
            this.stemsControl.Margin = new System.Windows.Forms.Padding(4);
            this.stemsControl.Name = "stemsControl";
            this.stemsControl.Padding = new System.Windows.Forms.Padding(0, 0, 0, 6);
            this.stemsControl.Size = new System.Drawing.Size(622, 156);
            this.stemsControl.TabIndex = 1;
            // 
            // samplerControl
            // 
            this.SamplerControl.Dock = System.Windows.Forms.DockStyle.Fill;
            this.SamplerControl.Location = new System.Drawing.Point(0, 0);
            this.SamplerControl.Margin = new System.Windows.Forms.Padding(5);
            this.SamplerControl.Name = "SamplerControl";
            this.SamplerControl.Size = new System.Drawing.Size(648, 664);
            this.SamplerControl.TabIndex = 0;
            // 
            // MixerControl
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(8F, 16F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.pnlBackground);
            this.Margin = new System.Windows.Forms.Padding(4);
            this.Name = "MixerControl";
            this.Size = new System.Drawing.Size(1287, 676);
            this.pnlBackground.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.spllLeftRight.Panel1)).EndInit();
            this.spllLeftRight.Panel1.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.spllLeftRight.Panel2)).EndInit();
            this.spllLeftRight.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.spllLeftRight)).EndInit();
            this.spllLeftRight.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.spltTopBottom.Panel1)).EndInit();
            this.spltTopBottom.Panel1.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.spltTopBottom.Panel2)).EndInit();
            this.spltTopBottom.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.spltTopBottom)).EndInit();
            this.spltTopBottom.ResumeLayout(false);
            this.ResumeLayout(false);

        }

        #endregion

        private Halloumi.Common.Windows.Controls.Panel pnlBackground;
        private ComponentFactory.Krypton.Toolkit.KryptonSplitContainer spllLeftRight;
        private ComponentFactory.Krypton.Toolkit.KryptonSplitContainer spltTopBottom;
        private TrackMixerControl trackMixerControl;
        private StemsControl stemsControl;
        private MixOverviewControl mixOverviewControl;
    }
}
