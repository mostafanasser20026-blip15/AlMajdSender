using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;

namespace AlMajdSender
{
    public class ContactInfo
    {
        public string Name { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string Status { get; set; } = "انتظار";
    }

    public class LogEntry
    {
        public string Date { get; set; } = "";
        public string Name { get; set; } = "";
        public string Number { get; set; } = "";
        public string Status { get; set; } = "";
    }

    public partial class MainWindow : Window
    {
        private static readonly HttpClient client = new HttpClient();
        public ObservableCollection<ContactInfo> Contacts { get; set; } = new();

        private CancellationTokenSource? _cts;
        private bool isPaused = false;

        private string dbPath = "Data Source=MajdData.db";

        public MainWindow()
        {
            InitializeComponent();
            InitDatabase();
            dgNumbers.ItemsSource = Contacts;
            RefreshDashboard();
        }

        private void InitDatabase()
        {
            using var conn = new SqliteConnection(dbPath);
            conn.Open();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS Logs (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT,
                    Number TEXT,
                    Status TEXT,
                    Date TEXT
                )";
            cmd.ExecuteNonQuery();
        }

        private async void btnSend_Click(object sender, RoutedEventArgs e)
        {
            if (Contacts.Count == 0)
            {
                MessageBox.Show("لا توجد أرقام");
                return;
            }

            btnSend.IsEnabled = false;
            _cts = new CancellationTokenSource();

            int minDelay = int.Parse(txtMinDelay.Text);
            int maxDelay = int.Parse(txtMaxDelay.Text);
            int batchSize = int.Parse(txtBatchSize.Text);
            int batchPause = int.Parse(txtBatchPause.Text);

            int sentCount = 0;
            Random rnd = new();

            foreach (var contact in Contacts)
            {
                if (_cts.IsCancellationRequested) break;

                contact.Status = "جاري الإرسال...";
                RefreshGrid();

                string msg = txtMessage.Text.Replace("[الاسم]", contact.Name);
                bool sent = await SendToApi(contact.PhoneNumber, msg);

                contact.Status = sent ? "تم الإرسال" : "فشل";
                SaveToLog(contact.Name, contact.PhoneNumber, contact.Status);
                RefreshGrid();

                sentCount++;

                if (sentCount % batchSize == 0)
                {
                    await Task.Delay(TimeSpan.FromMinutes(batchPause));
                }

                int delay = rnd.Next(minDelay, maxDelay);
                await Task.Delay(TimeSpan.FromSeconds(delay));
            }

            btnSend.IsEnabled = true;
            RefreshDashboard();
        }

        private async Task<bool> SendToApi(string number, string msg)
        {
            try
            {
                var payload = JsonConvert.SerializeObject(new
                {
                    number = number,
                    message = msg
                });

                var content = new StringContent(payload, Encoding.UTF8);
                content.Headers.ContentType =
                    new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

                var res = await client.PostAsync("http://localhost:3000/send", content);
                return res.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        private void SaveToLog(string name, string number, string status)
        {
            using var conn = new SqliteConnection(dbPath);
            conn.Open();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Logs(Name,Number,Status,Date) VALUES($n,$p,$s,$d)";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$p", number);
            cmd.Parameters.AddWithValue("$s", status);
            cmd.Parameters.AddWithValue("$d", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            cmd.ExecuteNonQuery();
        }

        private void RefreshDashboard()
        {
            var history = new List<LogEntry>();
            int success = 0, failed = 0;

            using var conn = new SqliteConnection(dbPath);
            conn.Open();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM Logs ORDER BY Id DESC";
            using var r = cmd.ExecuteReader();

            while (r.Read())
            {
                var entry = new LogEntry
                {
                    Date = r["Date"].ToString()!,
                    Name = r["Name"].ToString()!,
                    Number = r["Number"].ToString()!,
                    Status = r["Status"].ToString()!
                };

                history.Add(entry);
                if (entry.Status.Contains("تم")) success++;
                else failed++;
            }

            dgHistory.ItemsSource = history;
            lblTotalSuccess.Text = success.ToString();
            lblTotalFailed.Text = failed.ToString();
            lblTotalNumbers.Text = history.Count.ToString();
        }

        private void RefreshGrid()
        {
            CollectionViewSource.GetDefaultView(dgNumbers.ItemsSource).Refresh();
        }

        private void btnClearNumbers_Click(object sender, RoutedEventArgs e)
        {
            Contacts.Clear();
        }

        private void btnMenuSend_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 0;
        private void btnMenuNumbers_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 1;
        private void btnMenuSettings_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedIndex = 2;
        private void btnMenuReports_Click(object sender, RoutedEventArgs e)
        {
            RefreshDashboard();
            MainTabs.SelectedIndex = 3;
        }
    }
}
