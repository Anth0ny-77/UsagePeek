using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Peek {
    // Only explicit user entries, with a known reset. Never infer one quota from another.
    sealed class Entry {
        public string Tool { get; set; }
        public string Label { get; set; }
        public double Used { get; set; }
        public long Reset { get; set; }
        public long Recorded { get; set; }
        public bool Valid(long now) {
            return (Tool=="claude" || Tool=="codex") &&
                (Label=="5 hour" || Label=="Weekly" || (Label=="Fable" && Tool=="claude")) &&
                Used>=0 && Used<=100 && Recorded>0 && Recorded<=now && Reset>now &&
                Reset-Recorded<=(Label=="5 hour"?5*3600:7*86400)+120;
        }
        public Meter ToMeter() {
            return new Meter{Label=Label,Used=Used,Reset=Reset,Manual=true};
        }
    }

    // Only opened on an explicit click. The overlay itself remains non-activating.
    sealed class Manual : Form {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            int dark=1;
            DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
        }
        readonly Preferences prefs;
        string T(string pl,string en) { return prefs.T(pl,en); }
        readonly ComboBox type=new ComboBox();
        readonly ComboBox unit=new ComboBox();
        readonly TextBox percent=new TextBox();
        readonly DateTimePicker reset=new DateTimePicker();
        readonly Label info=new Label();
        readonly Button clear=new Button();
        static readonly string[] Tools={"claude","claude","claude","codex","codex"};
        static readonly string[] Names={"Fable","5 hour","Weekly","5 hour","Weekly"};
        string Tool { get { return Tools[type.SelectedIndex]; } }
        string NameOfLimit { get { return Names[type.SelectedIndex]; } }
        void Add(Control control,int x,int y,int width,int h) {
            control.SetBounds(x,y,width,h);
            Controls.Add(control);
        }
        public Manual(Preferences settings) {
            SuspendLayout();
            prefs=settings;
            Text=T("UasgePeek  ·  Limity z aplikacji","UasgePeek  ·  App limits");
            TopMost=true;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;
            BackColor=Color.Black;
            ForeColor=Color.White;
            Font=new Font("Segoe UI Semibold",10f);
            ClientSize=new Size(358,321);
            AutoScaleDimensions=new SizeF(96f,96f);
            AutoScaleMode=AutoScaleMode.Dpi;
            foreach (var box in new[]{type,unit}) {
                box.FlatStyle=FlatStyle.Flat;
                box.BackColor=Color.FromArgb(38,38,41);
                box.ForeColor=Color.White;
            }
            percent.BackColor=Color.FromArgb(38,38,41);
            percent.ForeColor=Color.White;
            percent.BorderStyle=BorderStyle.FixedSingle;
            Add(new Label{Text=T("Model lub okno limitu","Model or limit window")} ,18,15,315,24);
            type.DropDownStyle=ComboBoxStyle.DropDownList;
            type.Items.AddRange(new[]{T("Claude   ·   Fable (tydzień)","Claude   ·   Fable (weekly)"),T("Claude   ·   5 godz.","Claude   ·   5 hour"),T("Claude   ·   Tydzień","Claude   ·   Weekly"),
                T("ChatGPT / Codex   ·   5 godz.","ChatGPT / Codex   ·   5 hour"),T("ChatGPT / Codex   ·   Tydzień","ChatGPT / Codex   ·   Weekly")});
            Add(type,18,40,322,28);
            unit.DropDownStyle=ComboBoxStyle.DropDownList;
            unit.Items.AddRange(new[]{T("Wykorzystano (%)","Used (%)"),T("Pozostało (%)","Remaining (%)")});
            Add(unit,18,82,206,28);
            Add(percent,235,82,105,28);
            Add(new Label{Text=T("Odnowienie (czas lokalny)","Reset (local time)")},18,124,319,23);
            reset.Format=DateTimePickerFormat.Custom;
            reset.CustomFormat="dd.MM.yyyy    HH:mm";
            reset.ShowUpDown=true;
            reset.ShowCheckBox=true;
            Add(reset,18,148,322,28);
            info.ForeColor=Color.Silver;
            Add(info,18,187,322,71);
            clear.Text=T("Usuń wpis","Remove entry");
            var save=new Button{Text=T("Zapisz","Save")};
            foreach(var button in new[]{clear,save}) {
                button.FlatStyle=FlatStyle.Flat;
                button.FlatAppearance.BorderColor=Color.DimGray;
                button.FlatAppearance.MouseOverBackColor=Color.FromArgb(42,42,45);
            }
            Add(clear,18,265,131,36);
            Add(save,209,265,131,36);
            ResumeLayout(true);
            AcceptButton=save;
            type.SelectedIndexChanged+=delegate { SelectLimit(); };
            type.SelectedIndex=0;
            save.Click+=delegate { ApplyEntry(); };
            clear.Click+=delegate {
                prefs.RemoveEntry(Tool,NameOfLimit);
                DialogResult=DialogResult.OK;
            };
        }
        void SelectLimit() {
            var entry=prefs.Entries.FirstOrDefault(e=>e.Tool==Tool && e.Label==NameOfLimit && e.Valid(Read.Now));
            bool left=prefs.Left(NameOfLimit=="Fable"?"fable":Tool);
            unit.SelectedIndex=left?1:0;
            percent.Text=entry==null ? "" : (left ? 100-entry.Used : entry.Used).ToString(
                "0.##",System.Globalization.CultureInfo.GetCultureInfo(T("pl-PL","en-US")));
            reset.Value=entry==null ? DateTime.Now : DateTimeOffset.FromUnixTimeSeconds(entry.Reset).LocalDateTime;
            reset.Checked=entry!=null;
            clear.Visible=entry!=null;
            info.Text=entry!=null
                ? T("Wpis ręczny z ","Manual entry from ")+DateTimeOffset.FromUnixTimeSeconds(entry.Recorded).LocalDateTime.ToString("dd.MM, HH:mm")+T(".\nDane automatyczne mają pierwszeństwo.",".\nAutomatic data takes priority.")
                : (NameOfLimit=="Fable" ? T("Wpisz tylko osobny limit Fable z ekranu Usage w Claude. Nie przeliczaj go z Weekly.","Enter the separate Fable limit in Claude Usage. Do not infer it from Weekly.")
                    : T("Przepisz wartość i termin z ekranu Usage. Wpis ręczny wygaśnie przy odnowieniu.","Copy the value and reset time from Usage. The entry expires at reset."));
        }
        void ApplyEntry() {
            double n;
            if(!double.TryParse(percent.Text.Trim().Replace(',','.'),System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,out n) || !(n>=0 && n<=100)) {
                info.Text=T("Wpisz procent od 0 do 100.","Enter a percentage from 0 to 100.");
                return;
            }
            var value=reset.Value;
            if(!reset.Checked || TimeZoneInfo.Local.IsInvalidTime(value)) {
                info.Text=T("Wybierz prawidłowy termin odnowienia.","Choose a valid reset time.");
                return;
            }
            long when=new DateTimeOffset(value).ToUnixTimeSeconds();
            var e=new Entry{ Tool=Tool,Label=NameOfLimit,Used=unit.SelectedIndex==1 ? 100-n : n,
                Reset=when-when%60,Recorded=Read.Now };
            if(!e.Valid(Read.Now)) {
                info.Text=NameOfLimit=="5 hour" ? T("Podaj termin w ciągu kolejnych 5 godzin.","Choose a time in the next 5 hours.") :
                    T("Podaj termin w ciągu kolejnych 7 dni.","Choose a time in the next 7 days.");
                return;
            }
            prefs.AddEntry(e);
            DialogResult=DialogResult.OK;
        }
    }
}
