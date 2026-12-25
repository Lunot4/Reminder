using System;
using System.IO;
using System.Globalization;
using System.Windows.Forms;
using System.Drawing;
using System.Media;
using System.Linq;
using System.Text;
using System.Security.Principal;

static class Reminder {
    static readonly string User = WindowsIdentity.GetCurrent().Name;
    static readonly string Prefix = "ReminderPublic-" + WindowsIdentity.GetCurrent().User.Value + "-";
    static dynamic folder, service;
    static readonly string Exe = Application.ExecutablePath;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static dynamic Find(string id) {
        Guid.ParseExact(id, "N");
        dynamic t = folder.GetTask(Prefix + id);
        if (!String.Equals((string)t.Definition.Actions.Item(1).Path, Exe, StringComparison.OrdinalIgnoreCase))
            throw new Exception("Другая установка Reminder.");
        return t;
    }

    static string Add(DateTime when, string message, bool check = false) {
        if (when <= DateTime.Now) throw new Exception("Укажи время в будущем.");
        if (String.IsNullOrWhiteSpace(message) || message.Length > 1500)
            throw new Exception("Нужен текст от 1 до 1500 символов.");
        string id = Guid.NewGuid().ToString("N");
        dynamic d = service.NewTask(0);
        d.RegistrationInfo.Description = message;
        d.Principal.UserId = User;
        d.Principal.LogonType = 3; // interactive user
        d.Principal.RunLevel = 0;
        d.Settings.StartWhenAvailable = true;
        d.Settings.DisallowStartIfOnBatteries = false;
        d.Settings.StopIfGoingOnBatteries = false;
        d.Settings.ExecutionTimeLimit = "PT24H";
        d.Settings.DeleteExpiredTaskAfter = "PT1H";
        dynamic trigger = d.Triggers.Create(1);
        trigger.StartBoundary = when.ToString("yyyy-MM-ddTHH:mm:ss", Inv);
        trigger.EndBoundary = when.AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss", Inv);
        dynamic action = d.Actions.Create(0);
        action.Path = Exe;
        action.Arguments = (check ? "probe " : "ring ") + id;
        folder.RegisterTaskDefinition(Prefix + id, d, 2, User, null, 3);
        return id;
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder output, int length, IntPtr hwnd);
    static bool Audio(string command) { return mciSendString(command,null,0,IntPtr.Zero)==0; }
    static string Config = Path.Combine(Application.StartupPath,"sound.txt");
    static string Track() {
        return File.Exists(Config) ? File.ReadAllText(Config).Trim() :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Media","Alarm01.wav");
    }
    static bool OpenTrack(string file) {
        return File.Exists(file) && file.IndexOf('"') < 0 &&
            Audio("open \""+file+"\" type mpegvideo alias chime");
    }
    static Region Round(int w,int h,int r) {
        using(var p=new System.Drawing.Drawing2D.GraphicsPath()){
            p.AddArc(0,0,r,r,180,90); p.AddArc(w-r,0,r,r,270,90);
            p.AddArc(w-r,h-r,r,r,0,90); p.AddArc(0,h-r,r,r,90,90);
            p.CloseFigure(); return new Region(p);
        }
    }
    static Button Btn(string text,int x,int y,int width,Color bg,Color fg) {
        var b=new Button { Text=text, Bounds=new Rectangle(x,y,width,36), FlatStyle=FlatStyle.Flat,
            BackColor=bg,ForeColor=fg,Cursor=Cursors.Hand,Font=new Font("Segoe UI",10,FontStyle.Bold),
            Region=Round(width,36,18),UseVisualStyleBackColor=false };
        b.FlatAppearance.BorderSize=0;
        return b;
    }
    static void Ring(string text, bool probe, bool preview=false) {
        Application.EnableVisualStyles();
        using(var f=new Form())
        using(var fallback=new SoundPlayer(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Media","Alarm01.wav")))
        using(var dual=new AlarmOutputs()) using(var pcm=new SoundPlayer())
        using(var timer=new Timer {Interval=60000})
        using(var tip=new ToolTip()) {
            var bg=Color.FromArgb(23,25,36);
            var muted=Color.FromArgb(174,182,207);
            var mint=Color.FromArgb(109,235,200);
            var soft=Color.FromArgb(45,49,66);
            f.FormBorderStyle=FormBorderStyle.None;
            f.TopMost=true; f.StartPosition=FormStartPosition.CenterScreen;
            f.Text="Напоминание"; f.BackColor=bg; f.KeyPreview=true;
            string[] parts=text.Split(new[]{'|'},2);
            string title=parts[0].Trim();
            string note=parts.Length>1 ? parts[1].Trim() : "";
            if(title.Length>70) {note=title+"  "+note; title="Напоминание";}
            var heading=new Label { Text=title, ForeColor=Color.White, Location=new Point(20,53),
                Font=new Font("Segoe UI",15,FontStyle.Bold), MaximumSize=new Size(352,0), AutoSize=true, UseMnemonic=false };
            f.Controls.Add(heading);
            var detail=new Label {Text=note,ForeColor=muted,Font=new Font("Segoe UI",10),
                AutoSize=true,MaximumSize=new Size(350,0),UseMnemonic=false};
            var panel=new Panel {Location=new Point(21,heading.Bottom+5),Width=358};
            panel.Controls.Add(detail);
            panel.Height=note.Length==0 ? 0 : Math.Min(detail.PreferredHeight,165);
            if(detail.PreferredHeight>165){detail.MaximumSize=new Size(330,0);panel.AutoScroll=true;}
            f.Controls.Add(panel);
            int row=panel.Bottom+17;
            f.ClientSize=new Size(396,row+56);
            f.Region=Round(f.Width,f.Height,34);
            var label=new Label {Text=DateTime.Now.ToString("HH:mm")+"   /   НАПОМИНАНИЕ",
                ForeColor=mint,AutoSize=true,Location=new Point(54,21),Font=new Font("Segoe UI",9,FontStyle.Bold)};
            var tune=Btn("♪",286,11,45,soft,mint);
            var mute=Btn("◼",337,11,38,soft,muted);
            var later=Btn("Отложить на 5 мин",22,row,202,soft,Color.White);
            var close=Btn("Закрыть",234,row,140,mint,bg);
            tip.SetToolTip(tune,"Выбрать мелодию для следующих напоминаний");
            tip.SetToolTip(mute,"Остановить звук");
            tune.AccessibleName="Выбрать мелодию"; mute.AccessibleName="Остановить звук";
            f.Controls.AddRange(new Control[]{label,tune,mute,later,close});
            f.Paint+=delegate(object sender,PaintEventArgs e){
                var g=e.Graphics;
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using(var pen=new Pen(mint,2)){
                    g.DrawEllipse(pen,24,20,18,18); g.DrawLine(pen,33,23,33,29);g.DrawLine(pen,33,29,37,31);
                    g.DrawLine(pen,24,21,28,17);g.DrawLine(pen,38,17,42,21);
                }
            };
            Point offset=Point.Empty;
            foreach(Control surface in new Control[]{f,label,heading,detail}) {
                surface.MouseDown+=delegate {offset=f.PointToClient(Cursor.Position);};
                surface.MouseMove+=delegate(object sender,MouseEventArgs e){
                    if(e.Button==MouseButtons.Left) f.Location=Point.Subtract(Cursor.Position,new Size(offset));
                };
            }
            Action stop=delegate {timer.Stop();Audio("close chime");dual.Dispose();pcm.Stop();fallback.Stop();mute.Enabled=false;};
            timer.Tick+=delegate {stop();};
            mute.Click+=delegate {stop();};
            close.Click+=delegate {f.Close();};
            f.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape)f.Close();};
            tune.Click+=delegate {
                stop();
                using(var picker=new OpenFileDialog {Filter="Музыка|*.mp3;*.wav",Title="Выбери мелодию"}) {
                    if(picker.ShowDialog(f)!=DialogResult.OK)return;
                    try {
                        if(!OpenTrack(picker.FileName))throw new Exception("Файл не воспроизводится.");
                        Audio("close chime"); File.WriteAllText(Config,picker.FileName);
                        tip.Show("Сохранено: "+picker.SafeFileName,tune,0,36,2500);
                    } catch(Exception e){MessageBox.Show(f,e.Message,"Мелодия");}
                }
            };
            later.Click+=delegate {
                stop();
                try {Add(DateTime.Now.AddMinutes(5),text);f.Close();}
                catch(Exception e){MessageBox.Show(f,e.Message,"Не удалось отложить");}
            };
            if(preview){ f.Opacity=0; f.ShowInTaskbar=false; f.Show(); f.PerformLayout();
                using(var bmp=new Bitmap(f.Width,f.Height)){
                    f.DrawToBitmap(bmp,f.ClientRectangle);
                    bmp.Save(Path.Combine(Application.StartupPath,"preview.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
                return;
            }
            if(probe){
                fallback.Load();
                if(Track().EndsWith(".wav",StringComparison.OrdinalIgnoreCase)){pcm.SoundLocation=Track();pcm.Load();return;}
                if(!OpenTrack(Track()))throw new Exception("Не удалось открыть аудиофайл");
                Audio("close chime");return;
            }
            f.Shown+=delegate {
                close.Focus();
                try {
                    string path=Track();
                    if(path.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)){
                        if(!dual.Play(path)){pcm.SoundLocation=path;
                        pcm.Load();
                        pcm.PlayLooping();}
                    } else if(!OpenTrack(path) || !Audio("play chime repeat")) throw new Exception();
                    tip.SetToolTip(tune,Path.GetFileName(Track())+" · Выбрать мелодию");
                } catch {
                    Audio("close chime");
                    try {fallback.PlayLooping();} catch {SystemSounds.Exclamation.Play();}
                }
                timer.Start();
            };
            try {Application.Run(f);} finally {stop();}
        }
    }

    [STAThread]
    static int Main(string[] a) {
        try {
            if (a.Length != 0 && a[0] != "ring" && a[0] != "probe") {
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
                Console.SetError(new StreamWriter(Console.OpenStandardError(),new UTF8Encoding(false)){AutoFlush=true});
            }
            service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            service.Connect();
            folder = service.GetFolder(@"\");
            string op = a.Length == 0 ? "list" : a[0];
            if(op=="outputs"){using(var test=new AlarmOutputs())return test.Play(Track(),true)?0:1;} else if (op == "preview") Ring("Встреча по сайту | Обсудить расчёт стоимости ремонта",false,true); else if (op == "audio-check") Ring("Проверка",true); else if (op == "list") {
                var rows = new System.Collections.Generic.List<string>();
                foreach (dynamic t in folder.GetTasks(0)) {
                    string name = t.Name;
                    if (!name.StartsWith(Prefix,StringComparison.Ordinal)) continue;
                    DateTime next = t.NextRunTime;
                    if (next <= DateTime.Now) continue;
                    rows.Add(next.ToString("yyyy-MM-dd HH:mm:ss") + "  " + t.Definition.RegistrationInfo.Description +
                        "  [" + name.Substring(Prefix.Length) + "]");
                }
                rows.Sort();
                string result = rows.Count == 0 ? "Нет предстоящих напоминаний" : String.Join(Environment.NewLine,rows);
                if (a.Length == 0) MessageBox.Show(result,"Напоминания"); else Console.WriteLine(result);
            } else if (op == "after" || op == "at" || op == "check") {
                DateTime when = op == "at" ? DateTime.ParseExact(a[1],"yyyy-MM-dd HH:mm:ss",Inv)
                    : DateTime.Now.AddSeconds(Int32.Parse(a[1],Inv));
                string id = Add(when, op == "check" ? "Проверка Reminder" : String.Join(" ",a.Skip(2)),op=="check");
                Console.WriteLine(id+" "+when.ToString("yyyy-MM-dd HH:mm:ss"));
            } else if (op == "cancel") {
                dynamic t = Find(a[1]);
                if ((int)t.State == 4) throw new Exception("Уже запущено.");
                folder.DeleteTask(Prefix+a[1],0);
                Console.WriteLine("OK");
            } else if (op == "ring" || op == "probe") {
                dynamic t = Find(a[1]);
                if ((string)t.Definition.Actions.Item(1).Arguments != op+" "+a[1]) return 2;
                Ring((string)t.Definition.RegistrationInfo.Description, op=="probe");
            } else throw new Exception("after <секунды> <текст> | at <дата и время> <текст> | list | cancel <id>");
            return 0;
        } catch(Exception e) {
            if (a.Length == 0 || a[0]=="ring") MessageBox.Show(e.Message,"Ошибка Reminder");
            else Console.Error.WriteLine(e.ToString());
            return 1;
        }
    }
}



