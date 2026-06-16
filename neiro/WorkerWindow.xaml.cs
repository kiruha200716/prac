using System;
using System.Data;
using System.Data.SqlClient;
using System.Windows;
using System.Windows.Controls;

namespace neiro
{
    public partial class WorkerWindow : Window
    {
        private string _conn;
        private int _workerId;

        public WorkerWindow(string connectionString, int workerId)
        {
            InitializeComponent();
            _conn = connectionString;
            _workerId = workerId;
            InitializeGridColumns();
            LoadStatusFilter();
            LoadAppointments();
        }

        private void LoadStatusFilter()
        {
            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand("SELECT Ид_статуса, Название FROM Статус", c))
            {
                var dt = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(dt);
                var allRow = dt.NewRow();
                allRow["Ид_статуса"] = System.DBNull.Value;
                allRow["Название"] = "Все";
                dt.Rows.InsertAt(allRow, 0);
                StatusFilterCombo.ItemsSource = dt.DefaultView;
                StatusFilterCombo.SelectedIndex = 0;
            }
        }

        private void InitializeGridColumns()
        {
            AppointmentsGrid.AutoGenerateColumns = false;
            AppointmentsGrid.Columns.Clear();
            AppointmentsGrid.Columns.Add(new DataGridTextColumn { Header = "Дата", Binding = new System.Windows.Data.Binding("Дата_время_начала") { StringFormat = "dd.MM.yyyy HH:mm" }, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            AppointmentsGrid.Columns.Add(new DataGridTextColumn { Header = "Клиент", Binding = new System.Windows.Data.Binding("Клиент"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            AppointmentsGrid.Columns.Add(new DataGridTextColumn { Header = "Процедура", Binding = new System.Windows.Data.Binding("Название"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            AppointmentsGrid.Columns.Add(new DataGridTextColumn { Header = "Статус", Binding = new System.Windows.Data.Binding("Статус"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        }

        private void LoadAppointments()
        {
            var sql = @"
SELECT z.Ид_записи, z.Дата_время_начала,
       (SELECT Фамилия + ' ' + Имя FROM Клиент c WHERE c.Ид_клиента = z.Ид_клиента) AS Клиент,
       (SELECT Название FROM Процедура p WHERE p.Ид_процедуры = z.Ид_процедуры) AS Название,
       (SELECT Название FROM Статус s WHERE s.Ид_статуса = z.Ид_статуса) AS Статус
FROM Запись z
WHERE z.Ид_записи IN (
    SELECT Ид_записи FROM Запись_работник zr WHERE zr.Ид_работника = @wid
)
";

            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand(sql, c))
            {
                cmd.Parameters.AddWithValue("@wid", _workerId);
                var dt = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(dt);
                AppointmentsGrid.ItemsSource = dt.DefaultView;
            }
        }

        private void StatusFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var sel = StatusFilterCombo.SelectedValue;
            if (sel == null || sel == DBNull.Value)
            {
                LoadAppointments();
                return;
            }

            int statusId;
            if (!int.TryParse(sel.ToString(), out statusId))
            {
                LoadAppointments();
                return;
            }

            var sql = @"
SELECT z.Ид_записи, z.Дата_время_начала,
       (SELECT Фамилия + ' ' + Имя FROM Клиент c WHERE c.Ид_клиента = z.Ид_клиента) AS Клиент,
       (SELECT Название FROM Процедура p WHERE p.Ид_процедуры = z.Ид_процедуры) AS Название,
       (SELECT Название FROM Статус s WHERE s.Ид_статуса = z.Ид_статуса) AS Статус
FROM Запись z
WHERE z.Ид_статуса = @sid
  AND z.Ид_записи IN (SELECT Ид_записи FROM Запись_работник WHERE Ид_работника = @wid)";

            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand(sql, c))
            {
                cmd.Parameters.AddWithValue("@sid", statusId);
                cmd.Parameters.AddWithValue("@wid", _workerId);
                var dt = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(dt);
                AppointmentsGrid.ItemsSource = dt.DefaultView;
            }
        }

        private void MarkDone_Click(object sender, RoutedEventArgs e)
        {
            if (AppointmentsGrid.SelectedItem is DataRowView drv)
            {
                if (drv.Row.Table.Columns.Contains("Ид_записи"))
                {
                    var idObj = drv["Ид_записи"];
                    if (int.TryParse(idObj.ToString(), out int appointmentId))
                    {
                        try
                        {
                            using (var c = new SqlConnection(_conn))
                            using (var cmd = new SqlCommand("UPDATE Запись SET Ид_статуса = 2 WHERE Ид_записи = @id AND Ид_статуса = 1", c))
                            {
                                cmd.Parameters.AddWithValue("@id", appointmentId);
                                c.Open();
                                var rows = cmd.ExecuteNonQuery();
                                if (rows > 0)
                                {
                                    MessageBox.Show("Статус успешно изменён.");
                                    LoadAppointments();
                                }
                                else
                                {
                                    MessageBox.Show("Нельзя изменить статус: либо запись уже имеет другой статус, либо запись отсутствует.");
                                }
                            }
                        }
                        catch (System.Exception ex)
                        {
                            MessageBox.Show("Ошибка при обновлении статуса: " + ex.Message);
                        }
                    }
                }
            }
            else
            {
                MessageBox.Show("Выберите запись.");
            }
        }
    }
}