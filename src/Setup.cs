using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Настройка подключения")]
[assembly: AssemblyDescription("Личный мастер установки и добавления подписки для Windows x64")]
[assembly: AssemblyProduct("Настройка подключения")]
[assembly: AssemblyVersion("1.0.0.0")]

internal sealed class Wizard : Form
{
    static readonly Color Ink = Color.FromArgb(25, 43, 62);
    static readonly Color Blue = Color.FromArgb(17, 83, 169);
    static readonly Color Soft = Color.FromArgb(239, 245, 253);
    readonly Label title, body, hintTitle, hint, footer;
    readonly Button go, close;
    readonly LinkLabel backup, copy;
    readonly ProgressBar bar;
    readonly Reinstall setup = new Reinstall();
    bool busy, finished;

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ??
                      Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
        if (!SetupCore.Supported(arch, Environment.OSVersion.Version.Build))
        {
            MessageBox.Show("Нужна 64-разрядная Windows 10 версии 1703 или новее на процессоре Intel или AMD. Установка не запускалась.",
                "Проверь версию Windows", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        bool first;
        using (var mutex = new Mutex(true, @"Local\PersonalConnectionSetup-062DEC52", out first))
        {
            if (!first) { MessageBox.Show("Мастер уже открыт. Переключись на него через Alt + Tab.", "Настройка подключения"); return; }
            using (var wizard = new Wizard()) Application.Run(wizard);
            mutex.ReleaseMutex();
        }
    }

    Wizard()
    {
        SuspendLayout();
        Font = new Font("Segoe UI", 10.5f);
        Text = "Настройка подключения";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(596, 446);
        MaximizeBox = false;
        BackColor = Color.White;
        ForeColor = Ink;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var stripe = new Panel { Dock = DockStyle.Top, Height = 5, BackColor = Blue };
        Controls.Add(stripe);
        title = Caption(28, 23, 540, 46, 18, true);
        body = Caption(30, 78, 538, 72, 11, false);
        hintTitle = Caption(30, 161, 536, 38, 11, true);
        hintTitle.ForeColor = Blue;
        hintTitle.BackColor = Soft;
        hintTitle.Padding = new Padding(12, 4, 10, 0);
        hint = Caption(30, 199, 536, 70, 10.5f, false);
        hint.BackColor = Soft;
        hint.TextAlign = ContentAlignment.TopLeft;
        hint.Padding = new Padding(12, 0, 10, 5);
        go = ButtonAt(30, 288, 354, true);
        go.Click += async (s,e) => {
            if (finished)
            {
                try { Process.Start(new ProcessStartInfo("https://gemini.google.com/"){ UseShellExecute=true }); }
                catch (Exception) { MessageBox.Show(this,"Введи gemini.google.com в адресной строке браузера.", Text); }
                return;
            }
            await Run();
        };
        close = ButtonAt(398, 288, 168, false);
        close.Text = "Закрыть";
        close.Click += (s,e) => Close();
        copy = LinkAt(30, 349, 280, "Скопировать ссылку");
        copy.Click += (s,e) => CopyUrl();
        backup = LinkAt(320, 349, 246, "Резервная копия");
        backup.Click += (s,e) => {
            try { Process.Start(new ProcessStartInfo(setup.BackupPath) { UseShellExecute=true }); }
            catch(Exception) { MessageBox.Show(this,"Копия сохранена в папке " + setup.BackupPath, Text); }
        };
        footer = Caption(30, 389, 540, 35, 9.5f, false);
        footer.ForeColor = Color.FromArgb(75, 96, 116);
        footer.Visible = false;
        bar = new ProgressBar { Left=30, Top=351, Width=536, Height=14, Visible=false };
        Controls.Add(bar);
        FormClosing += (s,e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        FormClosed += (s,e) => setup.Cleanup();
        CancelButton = close;
        AcceptButton = go;
        setup.Status = (heading,explanation) => Invoke(new Action(() => { title.Text=heading; body.Text=explanation; }));
        Ready();
        ResumeLayout(true);
    }

    Label Caption(int x, int y, int width, int height, float points, bool bold)
    {
        var label = new Label { Left=x, Top=y, Width=width, Height=height, TextAlign=ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", points, bold ? FontStyle.Bold : FontStyle.Regular), UseMnemonic=false };
        Controls.Add(label);
        return label;
    }

    LinkLabel LinkAt(int x, int y, int width, string text)
    {
        var link = new LinkLabel { Left=x, Top=y, Width=width, Height=32, Text=text, LinkColor=Blue,
            ActiveLinkColor=Ink, TextAlign=ContentAlignment.MiddleLeft, TabStop=true, LinkBehavior=LinkBehavior.HoverUnderline };
        Controls.Add(link);
        return link;
    }

    Button ButtonAt(int x, int y, int width, bool primary)
    {
        var button = new Button { Left=x, Top=y, Width=width, Height=46, FlatStyle=FlatStyle.Flat,
            BackColor = primary ? Blue : Color.White, ForeColor = primary ? Color.White : Ink,
            Cursor=Cursors.Hand, Font = new Font("Segoe UI", 11f, primary ? FontStyle.Bold : FontStyle.Regular) };
        button.FlatAppearance.BorderColor = primary ? Blue : Color.FromArgb(179,193,208);
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(13,66,136) : Soft;
        button.FlatAppearance.MouseDownBackColor = primary ? Ink : Soft;
        Controls.Add(button);
        return button;
    }

    void Toggle(bool state)
    {
        busy = state;
        bar.Visible = state;
        go.Enabled = !state && !setup.RestartRequired;
        close.Enabled = !state;
        copy.Visible = !state && SetupCore.Subscription != null;
        backup.Visible = !state && setup.BackupPath != null;
        footer.Visible = true;
        footer.Text = state ? "Не закрывай мастер до окончания настройки." :
            SetupCore.Subscription == null ? "При нажатии кнопки мастер прочитает ссылку из буфера обмена." :
            "Ссылку на подписку не нужно копировать второй раз.";
        if (state) { bar.Style=ProgressBarStyle.Marquee; bar.Value = 0; }
    }

    void Ready()
    {
        bool installed = Client.Find()!=null;
        title.Text = installed ? "Переустановка и настройка" : "Установка и настройка";
        body.Text = installed
           ? "Мастер скачает Happ 4.8.17, закроет программу, сохранит копию настроек и удалит старую версию. Новая установка сбросит настройки и подписки."
           : "Мастер скачает Happ 4.8.17, установит его со сбросом настроек и добавит подписку. Подтверди запросы Windows.";
        hintTitle.Text = "Сначала скопируй подписку";
        hint.Text = "На странице загрузки нажми «Скопировать подписку». Вернись сюда и нажми синюю кнопку. Мастер попробует выбрать «Нидерланды».";
        go.Text = installed ? "Переустановить и настроить" : "Установить и настроить";
        Toggle(false);
    }

    void Complete(bool requested)
    {
        finished=true;
        title.Text=requested ? "Выбраны Нидерланды" : "Выбери «Нидерланды» в Happ";
        body.Text = requested
            ? "Мастер отправил команду подключения. Дождись, пока в Happ появится таймер соединения. Если программа запросит подтверждение, согласись."
            : "Подтверди добавление подписки в Happ. Нажми «Нидерланды», затем кнопку подключения. Дождись таймера соединения.";
        hintTitle.Text = "Когда появится таймер";
        hint.Text = "Нажми «Открыть Gemini» в этом окне. Если список пуст, скопируй ссылку внизу, нажми «+» в Happ и добавь её из буфера обмена.";
        go.Text="Открыть Gemini";
    }

    void CopyUrl()
    {
        try
        {
            Clipboard.SetText(SetupCore.Subscription);
            MessageBox.Show(this, "В Happ нажми «+» и выбери добавление из буфера обмена. Затем нажми «Нидерланды» и кнопку подключения.",
                "Ссылка скопирована", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception)
        {
            MessageBox.Show(this,"Буфер обмена занят. Попробуй скопировать ссылку ещё раз.",Text);
        }
    }

    async Task Run()
    {
        if (SetupCore.Subscription == null)
        {
            string candidate = null;
            try { candidate = Clipboard.GetText(TextDataFormat.UnicodeText); } catch (Exception) {}
            if (!SetupCore.SetSubscription(candidate))
            {
                MessageBox.Show(this, "На странице загрузки нажми «Скопировать подписку». Затем вернись в мастер и нажми синюю кнопку ещё раз. Установка пока не началась.",
                                "Ссылка не найдена", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }
        Toggle(true);
        go.Text="Идёт настройка…";
        hintTitle.Text="Подтверди системные запросы";
        hint.Text="Сначала Windows может запросить разрешение на удаление, затем на установку. Когда откроется Happ, подтверди добавление подписки.";
        try
        {
            Client fresh = await Task.Run((Func<Client>)setup.Execute);
            title.Text="Добавляю подписку";
            body.Text="Если Happ попросит подтвердить добавление подписки, согласись. Мастер попробует выбрать «Нидерланды».";
            hintTitle.Text="Подключение для Gemini";
            hint.Text="Если список открылся, можешь сразу нажать «Нидерланды». Не выбирай общий профиль «Авто».";
            bool requested=false;
            try
            {
                fresh.Send(SetupCore.Import);
                Task<bool> select = Task.Run(() => Netherlands.TrySelect(fresh,setup.Dutch));
                if (await Task.WhenAny(select,Task.Delay(30000))==select && await select)
                {
                    fresh.Send("happ://connect");
                    requested=true;
                }
            }
            catch(Exception) { }
            Complete(requested);
        }
        catch(Exception error)
        {
            var windowsError = error as Win32Exception;
            title.Text = "Настройка остановлена";
            if (error is SetupProblem) body.Text=error.Message;
            else if (error is InvalidDataException) body.Text="Проверка файла не пройдена. Запусти загрузку заново.";
            else if (windowsError!=null && windowsError.NativeErrorCode==1223) body.Text="Windows отменила действие. Для продолжения потребуется подтвердить запрос.";
            else body.Text="Мастер не смог продолжить. Проверь свободное место и доступ к файлам. Код ошибки " + error.HResult.ToString("X8") + ".";
            if (setup.RestartRequired)
            {
                title.Text="Перезагрузи компьютер";
                hintTitle.Text="После перезагрузки";
                hint.Text="Выбери «Нидерланды» в списке серверов и нажми кнопку подключения.";
                go.Text="Установка завершена";
                return;
            }
            if (setup.Installed) { Complete(false); return; }
            hintTitle.Text = setup.Removed ? "Старая версия уже удалена" : "Как продолжить";
            hint.Text = setup.Removed
                ? "Нажми «Установить заново». Мастер повторит установку без удаления программы."
                : "Если подключение прервалось, открой Happ снова. Чтобы заново начать проверку, нажми кнопку ниже.";
            go.Text = setup.Removed ? "Установить заново" : "Повторить";
        }
        finally { Toggle(false); }
    }
}
