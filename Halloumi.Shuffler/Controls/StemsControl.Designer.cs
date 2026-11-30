namespace Halloumi.Shuffler.Controls
{
    partial class StemsControl
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        #region Component Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.pnlStems = new Halloumi.Common.Windows.Controls.Panel();
            this.lblStatus = new Halloumi.Common.Windows.Controls.Label();
            this.flpDelay = new System.Windows.Forms.FlowLayoutPanel();
            this.lblDelay = new Halloumi.Common.Windows.Controls.Label();
            this.rdbDelay1 = new ComponentFactory.Krypton.Toolkit.KryptonRadioButton();
            this.rdbDelay2 = new ComponentFactory.Krypton.Toolkit.KryptonRadioButton();
            this.rdbDelay5 = new ComponentFactory.Krypton.Toolkit.KryptonRadioButton();
            this.rdbDelay3 = new ComponentFactory.Krypton.Toolkit.KryptonRadioButton();
            this.rdbDelay6 = new ComponentFactory.Krypton.Toolkit.KryptonRadioButton();
            this.rdbDelay4 = new ComponentFactory.Krypton.Toolkit.KryptonRadioButton();
            this.rdbDelayNone = new ComponentFactory.Krypton.Toolkit.KryptonRadioButton();
            this.tblChannels = new System.Windows.Forms.TableLayoutPanel();
            this.linHeader = new ComponentFactory.Krypton.Toolkit.KryptonBorderEdge();
            this.pnlHeader = new ComponentFactory.Krypton.Toolkit.KryptonPanel();
            this.lblHeader = new ComponentFactory.Krypton.Toolkit.KryptonLabel();
            this.pnlStems.SuspendLayout();
            this.flpDelay.SuspendLayout();
            this.tblChannels.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.pnlHeader)).BeginInit();
            this.pnlHeader.SuspendLayout();
            this.SuspendLayout();
            //
            // pnlStems
            //
            this.pnlStems.BackColor = System.Drawing.Color.White;
            this.pnlStems.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.pnlStems.Controls.Add(this.lblStatus);
            this.pnlStems.Controls.Add(this.flpDelay);
            this.pnlStems.Controls.Add(this.tblChannels);
            this.pnlStems.Controls.Add(this.linHeader);
            this.pnlStems.Controls.Add(this.pnlHeader);
            this.pnlStems.Dock = System.Windows.Forms.DockStyle.Fill;
            this.pnlStems.Location = new System.Drawing.Point(0, 0);
            this.pnlStems.Margin = new System.Windows.Forms.Padding(4);
            this.pnlStems.Name = "pnlStems";
            this.pnlStems.Padding = new System.Windows.Forms.Padding(1);
            this.pnlStems.Size = new System.Drawing.Size(600, 290);
            this.pnlStems.TabIndex = 0;
            //
            // lblStatus
            //
            this.lblStatus.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblStatus.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
            this.lblStatus.ForeColor = System.Drawing.SystemColors.ControlText;
            this.lblStatus.Location = new System.Drawing.Point(1, 116);
            this.lblStatus.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this.lblStatus.Size = new System.Drawing.Size(596, 31);
            this.lblStatus.Style = Halloumi.Common.Windows.Controls.LabelStyle.Caption;
            this.lblStatus.TabIndex = 4;
            this.lblStatus.Text = "No stems.";
            this.lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            //
            // flpDelay
            //
            this.flpDelay.BackColor = System.Drawing.Color.Transparent;
            this.flpDelay.Controls.Add(this.lblDelay);
            this.flpDelay.Controls.Add(this.rdbDelay1);
            this.flpDelay.Controls.Add(this.rdbDelay2);
            this.flpDelay.Controls.Add(this.rdbDelay5);
            this.flpDelay.Controls.Add(this.rdbDelay3);
            this.flpDelay.Controls.Add(this.rdbDelay6);
            this.flpDelay.Controls.Add(this.rdbDelay4);
            this.flpDelay.Controls.Add(this.rdbDelayNone);
            this.flpDelay.Dock = System.Windows.Forms.DockStyle.Top;
            this.flpDelay.Location = new System.Drawing.Point(1, 82);
            this.flpDelay.Margin = new System.Windows.Forms.Padding(4);
            this.flpDelay.Name = "flpDelay";
            this.flpDelay.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this.flpDelay.Size = new System.Drawing.Size(596, 34);
            this.flpDelay.TabIndex = 3;
            this.flpDelay.WrapContents = false;
            //
            // lblDelay
            //
            this.lblDelay.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
            this.lblDelay.Location = new System.Drawing.Point(10, 0);
            this.lblDelay.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            this.lblDelay.Name = "lblDelay";
            this.lblDelay.Size = new System.Drawing.Size(124, 28);
            this.lblDelay.Style = Halloumi.Common.Windows.Controls.LabelStyle.Caption;
            this.lblDelay.TabIndex = 0;
            this.lblDelay.Text = "Delay:";
            this.lblDelay.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            //
            // rdbDelay1
            //
            this.rdbDelay1.Location = new System.Drawing.Point(142, 4);
            this.rdbDelay1.Margin = new System.Windows.Forms.Padding(4);
            this.rdbDelay1.Name = "rdbDelay1";
            this.rdbDelay1.Size = new System.Drawing.Size(46, 24);
            this.rdbDelay1.TabIndex = 1;
            this.rdbDelay1.Tag = "0.5";
            this.rdbDelay1.Values.Text = "1/2";
            this.rdbDelay1.CheckedChanged += new System.EventHandler(this.rdbDelay_CheckedChanged);
            //
            // rdbDelay2
            //
            this.rdbDelay2.Checked = true;
            this.rdbDelay2.Location = new System.Drawing.Point(196, 4);
            this.rdbDelay2.Margin = new System.Windows.Forms.Padding(4);
            this.rdbDelay2.Name = "rdbDelay2";
            this.rdbDelay2.Size = new System.Drawing.Size(46, 24);
            this.rdbDelay2.TabIndex = 2;
            this.rdbDelay2.Tag = "0.25";
            this.rdbDelay2.Values.Text = "1/4";
            this.rdbDelay2.CheckedChanged += new System.EventHandler(this.rdbDelay_CheckedChanged);
            //
            // rdbDelay5
            //
            this.rdbDelay5.Location = new System.Drawing.Point(250, 4);
            this.rdbDelay5.Margin = new System.Windows.Forms.Padding(4);
            this.rdbDelay5.Name = "rdbDelay5";
            this.rdbDelay5.Size = new System.Drawing.Size(52, 24);
            this.rdbDelay5.TabIndex = 3;
            this.rdbDelay5.Tag = "0.375";
            this.rdbDelay5.Values.Text = "1/4•";
            this.rdbDelay5.CheckedChanged += new System.EventHandler(this.rdbDelay_CheckedChanged);
            //
            // rdbDelay3
            //
            this.rdbDelay3.Location = new System.Drawing.Point(310, 4);
            this.rdbDelay3.Margin = new System.Windows.Forms.Padding(4);
            this.rdbDelay3.Name = "rdbDelay3";
            this.rdbDelay3.Size = new System.Drawing.Size(46, 24);
            this.rdbDelay3.TabIndex = 4;
            this.rdbDelay3.Tag = "0.125";
            this.rdbDelay3.Values.Text = "1/8";
            this.rdbDelay3.CheckedChanged += new System.EventHandler(this.rdbDelay_CheckedChanged);
            //
            // rdbDelay6
            //
            this.rdbDelay6.Location = new System.Drawing.Point(364, 4);
            this.rdbDelay6.Margin = new System.Windows.Forms.Padding(4);
            this.rdbDelay6.Name = "rdbDelay6";
            this.rdbDelay6.Size = new System.Drawing.Size(52, 24);
            this.rdbDelay6.TabIndex = 5;
            this.rdbDelay6.Tag = "0.1875";
            this.rdbDelay6.Values.Text = "1/8•";
            this.rdbDelay6.CheckedChanged += new System.EventHandler(this.rdbDelay_CheckedChanged);
            //
            // rdbDelay4
            //
            this.rdbDelay4.Location = new System.Drawing.Point(424, 4);
            this.rdbDelay4.Margin = new System.Windows.Forms.Padding(4);
            this.rdbDelay4.Name = "rdbDelay4";
            this.rdbDelay4.Size = new System.Drawing.Size(55, 24);
            this.rdbDelay4.TabIndex = 6;
            this.rdbDelay4.Tag = "0.0625";
            this.rdbDelay4.Values.Text = "1/16";
            this.rdbDelay4.CheckedChanged += new System.EventHandler(this.rdbDelay_CheckedChanged);
            //
            // rdbDelayNone
            //
            this.rdbDelayNone.Location = new System.Drawing.Point(487, 4);
            this.rdbDelayNone.Margin = new System.Windows.Forms.Padding(4);
            this.rdbDelayNone.Name = "rdbDelayNone";
            this.rdbDelayNone.Size = new System.Drawing.Size(61, 24);
            this.rdbDelayNone.TabIndex = 7;
            this.rdbDelayNone.Tag = "0";
            this.rdbDelayNone.Values.Text = "None";
            this.rdbDelayNone.CheckedChanged += new System.EventHandler(this.rdbDelay_CheckedChanged);
            //
            // tblChannels
            //
            this.tblChannels.BackColor = System.Drawing.Color.Transparent;
            this.tblChannels.ColumnCount = 4;
            this.tblChannels.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 118F));
            this.tblChannels.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 98F));
            this.tblChannels.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
            this.tblChannels.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tblChannels.Dock = System.Windows.Forms.DockStyle.Top;
            this.tblChannels.Location = new System.Drawing.Point(1, 29);
            this.tblChannels.Margin = new System.Windows.Forms.Padding(4);
            this.tblChannels.Name = "tblChannels";
            this.tblChannels.Padding = new System.Windows.Forms.Padding(6, 6, 6, 0);
            this.tblChannels.RowCount = 4;
            this.tblChannels.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 38F));
            this.tblChannels.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 38F));
            this.tblChannels.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 38F));
            this.tblChannels.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 38F));
            this.tblChannels.Size = new System.Drawing.Size(596, 158);
            this.tblChannels.TabIndex = 2;
            //
            // linHeader
            //
            this.linHeader.Dock = System.Windows.Forms.DockStyle.Top;
            this.linHeader.Location = new System.Drawing.Point(1, 28);
            this.linHeader.Margin = new System.Windows.Forms.Padding(4);
            this.linHeader.Name = "linHeader";
            this.linHeader.Size = new System.Drawing.Size(596, 1);
            this.linHeader.Text = "kryptonBorderEdge1";
            //
            // pnlHeader
            //
            this.pnlHeader.Controls.Add(this.lblHeader);
            this.pnlHeader.Dock = System.Windows.Forms.DockStyle.Top;
            this.pnlHeader.Location = new System.Drawing.Point(1, 1);
            this.pnlHeader.Margin = new System.Windows.Forms.Padding(4);
            this.pnlHeader.Name = "pnlHeader";
            this.pnlHeader.PanelBackStyle = ComponentFactory.Krypton.Toolkit.PaletteBackStyle.GridHeaderColumnCustom1;
            this.pnlHeader.Size = new System.Drawing.Size(596, 27);
            this.pnlHeader.TabIndex = 1;
            //
            // lblHeader
            //
            this.lblHeader.Dock = System.Windows.Forms.DockStyle.Left;
            this.lblHeader.LabelStyle = ComponentFactory.Krypton.Toolkit.LabelStyle.NormalPanel;
            this.lblHeader.Location = new System.Drawing.Point(0, 0);
            this.lblHeader.Margin = new System.Windows.Forms.Padding(4);
            this.lblHeader.Name = "lblHeader";
            this.lblHeader.Size = new System.Drawing.Size(50, 27);
            this.lblHeader.TabIndex = 0;
            this.lblHeader.Values.Text = "Stems";
            //
            // StemsControl
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(8F, 16F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.pnlStems);
            this.Margin = new System.Windows.Forms.Padding(4);
            this.Name = "StemsControl";
            this.Size = new System.Drawing.Size(600, 290);
            this.pnlStems.ResumeLayout(false);
            this.flpDelay.ResumeLayout(false);
            this.tblChannels.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.pnlHeader)).EndInit();
            this.pnlHeader.ResumeLayout(false);
            this.pnlHeader.PerformLayout();
            this.ResumeLayout(false);

        }

        #endregion

        private Halloumi.Common.Windows.Controls.Panel pnlStems;
        private System.Windows.Forms.TableLayoutPanel tblChannels;
        private System.Windows.Forms.FlowLayoutPanel flpDelay;
        private Halloumi.Common.Windows.Controls.Label lblDelay;
        private ComponentFactory.Krypton.Toolkit.KryptonRadioButton rdbDelay1;
        private ComponentFactory.Krypton.Toolkit.KryptonRadioButton rdbDelay2;
        private ComponentFactory.Krypton.Toolkit.KryptonRadioButton rdbDelay5;
        private ComponentFactory.Krypton.Toolkit.KryptonRadioButton rdbDelay3;
        private ComponentFactory.Krypton.Toolkit.KryptonRadioButton rdbDelay6;
        private ComponentFactory.Krypton.Toolkit.KryptonRadioButton rdbDelay4;
        private ComponentFactory.Krypton.Toolkit.KryptonRadioButton rdbDelayNone;
        private Halloumi.Common.Windows.Controls.Label lblStatus;
        private ComponentFactory.Krypton.Toolkit.KryptonBorderEdge linHeader;
        private ComponentFactory.Krypton.Toolkit.KryptonPanel pnlHeader;
        private ComponentFactory.Krypton.Toolkit.KryptonLabel lblHeader;
    }
}
