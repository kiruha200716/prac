using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using QRCoder;

namespace neiro
{
    public partial class ClientWindow : Window
    {
        private string _conn;
        private int _clientId;
        private bool _suppressHandlers = false;
        private DataTable _allProcedures;
        private DataTable _allWorkers;

        public ClientWindow(string connectionString, int clientId)
        {
            InitializeComponent();
            _conn = connectionString;
            _clientId = clientId;
            LoadProcedures();
            LoadWorkers();
            LoadMyAppointments();
        }

        private void LoadProcedures()
        {
            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand("SELECT Ид_процедуры, Название FROM Процедура", c))
            {
                _allProcedures = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(_allProcedures);
                ProceduresCombo.ItemsSource = _allProcedures.DefaultView;
            }
        }

        private void LoadWorkers()
        {
            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand("SELECT Ид_работника, Фамилия + ' ' + Имя AS Фамилия FROM Работник", c))
            {
                _allWorkers = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(_allWorkers);
                WorkersCombo.ItemsSource = _allWorkers.DefaultView;
            }
        }

        private void LoadMyAppointments()
        {
            var sql = @"
SELECT z.Ид_записи, z.Дата_время_начала,
       (SELECT Название FROM Процедура p WHERE p.Ид_процедуры = z.Ид_процедуры) AS Название,
       (SELECT TOP 1 r.Фамилия + ' ' + r.Имя FROM Работник r WHERE r.Ид_работника = (
           SELECT TOP 1 Ид_работника FROM Запись_работник WHERE Ид_записи = z.Ид_записи
       )) AS Работник,
       (SELECT Название FROM Статус s WHERE s.Ид_статуса = z.Ид_статуса) AS Статус
FROM Запись z
WHERE z.Ид_клиента = @cid";

            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand(sql, c))
            {
                cmd.Parameters.AddWithValue("@cid", _clientId);
                var dt = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(dt);
                MyAppointmentsGrid.ItemsSource = dt.DefaultView;
                GenerateClientQr();
            }
        }

        private void GenerateClientQr()
        {
            string last = string.Empty, first = string.Empty, patron = string.Empty, room = string.Empty;
            using (var c = new SqlConnection(_conn))
            {
                c.Open();
                using (var cmd = new SqlCommand("SELECT Фамилия, Имя, Отчество, Ид_клиента FROM Клиент WHERE Ид_клиента = @cid", c))
                {
                    cmd.Parameters.AddWithValue("@cid", _clientId);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            last = r["Фамилия"] == DBNull.Value ? string.Empty : r["Фамилия"].ToString();
                            first = r["Имя"] == DBNull.Value ? string.Empty : r["Имя"].ToString();
                            patron = r["Отчество"] == DBNull.Value ? string.Empty : r["Отчество"].ToString();
                        }
                    }
                }

                using (var cmd2 = new SqlCommand("SELECT Ид_номера FROM Номер_клиент WHERE Ид_клиента = @cid", c))
                {
                    cmd2.Parameters.AddWithValue("@cid", _clientId);
                    var res = cmd2.ExecuteScalar();
                    if (res != null && res != DBNull.Value)
                    {
                        var roomId = Convert.ToInt32(res);
                        using (var cmd3 = new SqlCommand("SELECT Номер FROM Номер WHERE Ид_номера = @nid", c))
                        {
                            cmd3.Parameters.AddWithValue("@nid", roomId);
                            var r2 = cmd3.ExecuteScalar();
                            if (r2 != null && r2 != DBNull.Value)
                                room = r2.ToString();
                        }
                    }
                }
            }

            var payload = $"{last};{first};{patron};{room}";

            try
            {
                using (var qrGenerator = new QRCodeGenerator())
                using (var qrData = qrGenerator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q))
                {
                    var base64 = new Base64QRCode(qrData).GetGraphic(20);
                    var idx = base64.IndexOf(",");
                    if (idx >= 0) base64 = base64.Substring(idx + 1);
                    var bytes = Convert.FromBase64String(base64);
                    using (var ms = new MemoryStream(bytes))
                    {
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.StreamSource = ms;
                        bi.EndInit();
                        QrCodeImage.Source = bi;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка при генерации QR: " + ex.Message);
            }
        }

        private void BookButton_Click(object sender, RoutedEventArgs e)
        {
            if (ProceduresCombo.SelectedValue == null || WorkersCombo.SelectedValue == null)
            {
                MessageBox.Show("Выберите процедуру и работника.");
                return;
            }

            var datePicker = this.FindName("AppointmentDatePicker") as System.Windows.Controls.DatePicker;
            var timeBox = this.FindName("AppointmentTimeText") as System.Windows.Controls.TextBox;

            if (datePicker == null || datePicker.SelectedDate == null)
            {
                MessageBox.Show("Выберите дату записи.");
                return;
            }

            var timeText = timeBox != null ? timeBox.Text.Trim() : string.Empty;
            if (!TimeSpan.TryParseExact(timeText, @"hh\:mm", CultureInfo.InvariantCulture, out var parsedTime))
            {
                MessageBox.Show("Введите время в формате hh:mm (например, 09:30).");
                return;
            }

            var appointmentDateTime = datePicker.SelectedDate.Value.Date + parsedTime;

            var procId = (int)ProceduresCombo.SelectedValue;
            var workerId = (int)WorkersCombo.SelectedValue;

            // проверка, что у работника есть специальность, разрешающая выполнять выбранную процедуру
            using (var cCheckSpec = new SqlConnection(_conn))
            using (var cmdSpec = new SqlCommand("SELECT COUNT(*) FROM Работник_специальность rs WHERE rs.Ид_работника=@wid AND rs.Ид_специальности IN (SELECT Ид_специальности FROM Специальность_процедура WHERE Ид_процедуры=@pid)", cCheckSpec))
            {
                cmdSpec.Parameters.AddWithValue("@wid", workerId);
                cmdSpec.Parameters.AddWithValue("@pid", procId);
                cCheckSpec.Open();
                var specCount = Convert.ToInt32(cmdSpec.ExecuteScalar());
                if (specCount == 0)
                {
                    MessageBox.Show("Выбранный работник не имеет специальности для выполнения этой процедуры.");
                    return;
                }
            }

            // проверка на дату в прошлом 
            if (appointmentDateTime <= DateTime.Now)
            {
                MessageBox.Show("Нельзя создать запись на прошедшую дату и время.");
                return;
            }

            using (var c = new SqlConnection(_conn))
            {
                c.Open();

                // проверка продолжительности процедуры
                int procDuration = 0;
                using (var cmdDur = new SqlCommand("SELECT Продолжительность_минуты FROM Процедура WHERE Ид_процедуры = @pid", c))
                {
                    cmdDur.Parameters.AddWithValue("@pid", procId);
                    var d = cmdDur.ExecuteScalar();
                    if (d != null && d != DBNull.Value)
                        procDuration = Convert.ToInt32(d);
                }

                var overlapSql = @"SELECT COUNT(*) FROM Запись z
WHERE z.Ид_записи IN (SELECT Ид_записи FROM Запись_работник WHERE Ид_работника = @wid)
  AND z.Дата_время_начала < DATEADD(minute, @newDur, @newStart)
  AND DATEADD(minute, (SELECT ISNULL(Продолжительность_минуты,0) FROM Процедура p WHERE p.Ид_процедуры = z.Ид_процедуры), z.Дата_время_начала) > @newStart";

                using (var chk = new SqlCommand(overlapSql, c))
                {
                    chk.Parameters.AddWithValue("@wid", workerId);
                    chk.Parameters.AddWithValue("@newDur", procDuration);
                    chk.Parameters.AddWithValue("@newStart", appointmentDateTime);
                    var cnt = Convert.ToInt32(chk.ExecuteScalar());
                    if (cnt > 0)
                    {
                        MessageBox.Show("Выбранный работник уже занят в это время.");
                        return;
                    }
                }

                // создание записи
                using (var tran = c.BeginTransaction())
                {
                    try
                    {
                        int newId;
                        using (var cmd = new SqlCommand("INSERT INTO Запись (Ид_процедуры, Ид_клиента, Ид_статуса, Дата_время_начала) VALUES (@p,@c,@s,@d); SELECT CAST(SCOPE_IDENTITY() AS int);", c, tran))
                        {
                            cmd.Parameters.AddWithValue("@p", procId);
                            cmd.Parameters.AddWithValue("@c", _clientId);
                            cmd.Parameters.AddWithValue("@s", 1);
                            cmd.Parameters.AddWithValue("@d", appointmentDateTime);
                            newId = Convert.ToInt32(cmd.ExecuteScalar());
                        }

                        using (var cmd2 = new SqlCommand("INSERT INTO Запись_работник (Ид_записи, Ид_работника) VALUES (@z,@w)", c, tran))
                        {
                            cmd2.Parameters.AddWithValue("@z", newId);
                            cmd2.Parameters.AddWithValue("@w", workerId);
                            cmd2.ExecuteNonQuery();
                        }

                        tran.Commit();
                    }
                    catch (Exception ex)
                    {
                        tran.Rollback();
                        MessageBox.Show("Ошибка при создании записи: " + ex.Message);
                        return;
                    }
                }
            }

            MessageBox.Show("Запись создана.");
            LoadMyAppointments();
        }

        private void WorkersCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressHandlers) return;

            // save previous selected procedure id
            int? prevProcId = null;
            if (ProceduresCombo.SelectedValue != null)
            {
                if (int.TryParse(ProceduresCombo.SelectedValue.ToString(), out var tmp)) prevProcId = tmp;
            }

            if (WorkersCombo.SelectedValue == null)
            {
                _suppressHandlers = true;
                LoadProcedures();
                if (prevProcId.HasValue)
                {
                    ProceduresCombo.SelectedValue = prevProcId.Value;
                }
                _suppressHandlers = false;
                return;
            }

            if (!int.TryParse(WorkersCombo.SelectedValue.ToString(), out var workerId))
            {
                return;
            }

            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand("SELECT p.Ид_процедуры, p.Название FROM Процедура p WHERE p.Ид_процедуры IN (SELECT sp.Ид_процедуры FROM Специальность_процедура sp WHERE sp.Ид_специальности IN (SELECT rs.Ид_специальности FROM Работник_специальность rs WHERE rs.Ид_работника=@wid))", c))
            {
                cmd.Parameters.AddWithValue("@wid", workerId);
                var dt = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(dt);
                _suppressHandlers = true;
                ProceduresCombo.ItemsSource = dt.DefaultView;
                // try restore previous selection if still available
                if (prevProcId.HasValue)
                {
                    bool found = false;
                    foreach (DataRow row in dt.Rows)
                    {
                        if (row["Ид_процедуры"] != DBNull.Value && Convert.ToInt32(row["Ид_процедуры"]) == prevProcId.Value)
                        {
                            ProceduresCombo.SelectedValue = prevProcId.Value;
                            found = true;
                            break;
                        }
                    }
                    if (!found) ProceduresCombo.SelectedIndex = -1;
                }
                _suppressHandlers = false;
            }
        }

        private void ProceduresCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressHandlers) return;

            // save previous selected worker id
            int? prevWorkerId = null;
            if (WorkersCombo.SelectedValue != null)
            {
                if (int.TryParse(WorkersCombo.SelectedValue.ToString(), out var tmpw)) prevWorkerId = tmpw;
            }

            if (ProceduresCombo.SelectedValue == null)
            {
                _suppressHandlers = true;
                LoadWorkers();
                if (prevWorkerId.HasValue)
                {
                    WorkersCombo.SelectedValue = prevWorkerId.Value;
                }
                _suppressHandlers = false;
                return;
            }

            if (!int.TryParse(ProceduresCombo.SelectedValue.ToString(), out var procId))
            {
                return;
            }

            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand("SELECT w.Ид_работника, w.Фамилия + ' ' + w.Имя AS Фамилия FROM Работник w WHERE w.Ид_работника IN (SELECT rs.Ид_работника FROM Работник_специальность rs WHERE rs.Ид_специальности IN (SELECT sp.Ид_специальности FROM Специальность_процедура sp WHERE sp.Ид_процедуры=@pid))", c))
            {
                cmd.Parameters.AddWithValue("@pid", procId);
                var dt = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(dt);
                _suppressHandlers = true;
                WorkersCombo.ItemsSource = dt.DefaultView;
                if (prevWorkerId.HasValue)
                {
                    bool found = false;
                    foreach (DataRow row in dt.Rows)
                    {
                        if (row["Ид_работника"] != DBNull.Value && Convert.ToInt32(row["Ид_работника"]) == prevWorkerId.Value)
                        {
                            WorkersCombo.SelectedValue = prevWorkerId.Value;
                            found = true;
                            break;
                        }
                    }
                    if (!found) WorkersCombo.SelectedIndex = -1;
                }
                _suppressHandlers = false;
            }
        }
    }
}
