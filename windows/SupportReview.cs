using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class SupportReview : Form
{
    readonly Font baseFont = new Font("Segoe UI", 10);
    readonly Font titleFont = new Font("Segoe UI", 13, FontStyle.Bold);

    internal SupportReview(string roleTitle, bool quickAssistAvailable, bool duplicateLaunch)
    {
        Text = "Review support request";
        Font = baseFont;
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = Color.FromArgb(250, 249, 246);
        ForeColor = Color.FromArgb(22, 22, 22);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 440);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(18) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));

        var header = new Label {
            Text = "Before opening Microsoft Quick Assist",
            Font = titleFont,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };

        string dupNote = duplicateLaunch
            ? "WARNING: A Quick Assist launch was requested within the last 15 seconds. Check your taskbar first.\r\n\r\n"
            : "";
        string qaNote = quickAssistAvailable
            ? "Quick Assist status: Registered on this Windows PC."
            : "Quick Assist status: Protocol not detected. You can still try launching or press Ctrl + Windows + Q.";

        var details = new TextBox {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            AccessibleName = "Permission and privacy review",
            Text = dupNote +
                "Requested role: " + roleTitle + "\r\n" +
                qaNote + "\r\n\r\n" +
                "1. Screen sharing: Handled separately inside Quick Assist. Nothing is shared by clicking Open.\r\n" +
                "2. Keyboard & mouse control: Separate approval inside Quick Assist. You can decline control even while sharing.\r\n" +
                "3. Privacy: Knock Knock will close its Local AI window, cancel pending AI requests, and pause reopening Local AI until you manually resume. Close other sensitive windows yourself.\r\n" +
                "4. Audio / Camera: Knock Knock never captures microphone or camera.\r\n" +
                "5. How to disconnect: Click Leave in Quick Assist (or close Quick Assist). Closing Knock Knock does NOT end Quick Assist.\r\n" +
                "6. Limitation: Knock Knock cannot detect active Quick Assist sessions or force-disconnect a viewer."
        };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var cancelBtn = new Button {
            Text = "Cancel (stay here)",
            DialogResult = DialogResult.Cancel,
            Width = 155,
            Height = 38,
            BackColor = Color.White,
            AccessibleName = "Cancel support launch"
        };
        var openBtn = new Button {
            Text = "Open Quick Assist once",
            DialogResult = DialogResult.OK,
            Width = 195,
            Height = 38,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(255, 207, 0),
            ForeColor = Color.Black,
            AccessibleName = "Confirm and open Quick Assist once"
        };
        buttons.Controls.AddRange(new Control[] { cancelBtn, openBtn });

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(details, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);

        AcceptButton = openBtn;
        CancelButton = cancelBtn;
        Shown += delegate { cancelBtn.Focus(); };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            baseFont.Dispose();
            titleFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
