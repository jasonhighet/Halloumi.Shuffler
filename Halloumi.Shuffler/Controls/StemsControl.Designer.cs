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
            this.flpButtons = new System.Windows.Forms.FlowLayoutPanel();
            this.btnFull = new ComponentFactory.Krypton.Toolkit.KryptonCheckButton();
            this.btnInstrumental = new ComponentFactory.Krypton.Toolkit.KryptonCheckButton();
            this.lblStatus = new Halloumi.Common.Windows.Controls.Label();
            this.linHeader = new ComponentFactory.Krypton.Toolkit.KryptonBorderEdge();
            this.pnlHeader = new ComponentFactory.Krypton.Toolkit.KryptonPanel();
            this.lblHeader = new ComponentFactory.Krypton.Toolkit.KryptonLabel();
            this.pnlStems.SuspendLayout();
            this.flpButtons.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.pnlHeader)).BeginInit();
            this.pnlHeader.SuspendLayout();
            this.SuspendLayout();
            //
            // pnlStems
            //
            this.pnlStems.BackColor = System.Drawing.SystemColors.Control;
            this.pnlStems.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.pnlStems.Controls.Add(this.flpButtons);
            this.pnlStems.Controls.Add(this.linHeader);
            this.pnlStems.Controls.Add(this.pnlHeader);
            this.pnlStems.Dock = System.Windows.Forms.DockStyle.Fill;
            this.pnlStems.Location = new System.Drawing.Point(0, 0);
            this.pnlStems.Margin = new System.Windows.Forms.Padding(4);
            this.pnlStems.Name = "pnlStems";
            this.pnlStems.Padding = new System.Windows.Forms.Padding(1);
            this.pnlStems.Size = new System.Drawing.Size(600, 96);
            this.pnlStems.Style = Halloumi.Common.Windows.Controls.PanelStyle.Content;
            this.pnlStems.TabIndex = 0;
            //
            // flpButtons
            //
            this.flpButtons.BackColor = System.Drawing.Color.Transparent;
            this.flpButtons.Controls.Add(this.btnFull);
            this.flpButtons.Controls.Add(this.btnInstrumental);
            this.flpButtons.Controls.Add(this.lblStatus);
            this.flpButtons.Dock = System.Windows.Forms.DockStyle.Fill;
            this.flpButtons.Location = new System.Drawing.Point(1, 29);
            this.flpButtons.Margin = new System.Windows.Forms.Padding(4);
            this.flpButtons.Name = "flpButtons";
            this.flpButtons.Padding = new System.Windows.Forms.Padding(6, 6, 6, 0);
            this.flpButtons.Size = new System.Drawing.Size(596, 64);
            this.flpButtons.TabIndex = 2;
            this.flpButtons.WrapContents = false;
            //
            // btnFull
            //
            this.btnFull.Location = new System.Drawing.Point(10, 10);
            this.btnFull.Margin = new System.Windows.Forms.Padding(4);
            this.btnFull.Name = "btnFull";
            this.btnFull.Size = new System.Drawing.Size(140, 38);
            this.btnFull.TabIndex = 0;
            this.btnFull.Values.Text = "Full";
            this.btnFull.Click += new System.EventHandler(this.btnFull_Click);
            //
            // btnInstrumental
            //
            this.btnInstrumental.Location = new System.Drawing.Point(158, 10);
            this.btnInstrumental.Margin = new System.Windows.Forms.Padding(4);
            this.btnInstrumental.Name = "btnInstrumental";
            this.btnInstrumental.Size = new System.Drawing.Size(140, 38);
            this.btnInstrumental.TabIndex = 1;
            this.btnInstrumental.Values.Text = "Instrumental";
            this.btnInstrumental.Click += new System.EventHandler(this.btnInstrumental_Click);
            //
            // lblStatus
            //
            this.lblStatus.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
            this.lblStatus.ForeColor = System.Drawing.SystemColors.ControlText;
            this.lblStatus.Location = new System.Drawing.Point(306, 6);
            this.lblStatus.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Size = new System.Drawing.Size(600, 46);
            this.lblStatus.Style = Halloumi.Common.Windows.Controls.LabelStyle.Caption;
            this.lblStatus.TabIndex = 2;
            this.lblStatus.Text = "No stems.";
            this.lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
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
            this.Size = new System.Drawing.Size(600, 96);
            this.pnlStems.ResumeLayout(false);
            this.flpButtons.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.pnlHeader)).EndInit();
            this.pnlHeader.ResumeLayout(false);
            this.pnlHeader.PerformLayout();
            this.ResumeLayout(false);

        }

        #endregion

        private Halloumi.Common.Windows.Controls.Panel pnlStems;
        private System.Windows.Forms.FlowLayoutPanel flpButtons;
        private ComponentFactory.Krypton.Toolkit.KryptonCheckButton btnFull;
        private ComponentFactory.Krypton.Toolkit.KryptonCheckButton btnInstrumental;
        private Halloumi.Common.Windows.Controls.Label lblStatus;
        private ComponentFactory.Krypton.Toolkit.KryptonBorderEdge linHeader;
        private ComponentFactory.Krypton.Toolkit.KryptonPanel pnlHeader;
        private ComponentFactory.Krypton.Toolkit.KryptonLabel lblHeader;
    }
}
