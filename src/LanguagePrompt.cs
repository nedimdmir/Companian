using System;
using System.Drawing;
using System.Windows.Forms;

namespace Companian
{
    /// <summary>Language-neutral selector shown once on first launch or after upgrading older settings.</summary>
    internal sealed class LanguagePrompt : Form
    {
        private readonly ComboBox choices;

        private LanguagePrompt()
        {
            Text = "Companian — Language / Sprache / Idioma / Langue / Dil";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(560, 248);
            Font = Fonts.Body;

            Theme theme = Theme.Get(false);
            BackColor = theme.Back;
            ForeColor = theme.Text;

            Panel card = new Panel
            {
                Location = new Point(18, 18),
                Size = new Size(524, 212),
                BackColor = theme.Surface
            };
            card.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen border = new Pen(theme.Border))
                    e.Graphics.DrawRectangle(border, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush accent = new SolidBrush(theme.Accent))
                    e.Graphics.FillRectangle(accent, 0, 0, card.Width, 3);
            };

            Label title = new Label
            {
                Text = "Choose language · Sprache · Idioma · Langue · Dil",
                AutoSize = true,
                Font = Fonts.Header,
                Location = new Point(24, 24),
                ForeColor = theme.Text,
                BackColor = theme.Surface
            };
            Label description = new Label
            {
                Text = "Select a language. You can change it later in Settings.\r\nBir dil seçin; daha sonra Ayarlar'dan değiştirebilirsiniz.",
                AutoSize = false,
                Size = new Size(476, 44),
                Location = new Point(26, 68),
                ForeColor = theme.Muted,
                BackColor = theme.Surface
            };
            choices = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(26, 134),
                Width = 216,
                Font = Fonts.Body,
                BackColor = theme.Input,
                ForeColor = theme.Text,
                FlatStyle = FlatStyle.Flat
            };
            choices.Items.AddRange(Lang.Names);
            int detected = Array.IndexOf(Lang.Codes, Lang.DetectDefault());
            choices.SelectedIndex = detected < 0 ? 1 : detected;

            Button continueButton = new Button
            {
                Text = "Start / Weiter / Iniciar / Démarrer / Başla",
                DialogResult = DialogResult.OK,
                AutoSize = true,
                MinimumSize = new Size(248, 40),
                Location = new Point(252, 129),
                BackColor = theme.Accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Font = Fonts.Bold,
                Cursor = Cursors.Hand
            };
            continueButton.FlatAppearance.BorderSize = 0;
            continueButton.FlatAppearance.MouseOverBackColor = theme.AccentHover;
            AcceptButton = continueButton;

            card.Controls.AddRange(new Control[] { title, description, choices, continueButton });
            Controls.Add(card);
        }

        public static string Choose(string preferredLanguage)
        {
            using (LanguagePrompt prompt = new LanguagePrompt())
            {
                int preferred = Array.IndexOf(Lang.Codes, preferredLanguage);
                if (preferred < 0) preferred = Array.IndexOf(Lang.Codes, Lang.DetectDefault());
                prompt.choices.SelectedIndex = preferred < 0 ? 1 : preferred;
                return prompt.ShowDialog() == DialogResult.OK
                    ? Lang.Codes[Math.Max(0, prompt.choices.SelectedIndex)]
                    : Lang.DetectDefault();
            }
        }
    }
}
