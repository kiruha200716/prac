using System.Data;
using System.Data.SqlClient;
using System.Windows;
using System.Windows.Controls;

namespace neiro
{
    public partial class AdminWindow : Window
    {
        private string _conn;
        public AdminWindow(string connectionString)
        {
            InitializeComponent();
            _conn = connectionString;
            LoadClients();
        }

        private void LoadClients()
        {
            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand("SELECT Ид_клиента, Фамилия, Имя, Отчество FROM Клиент", c))
            {
                var dt = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(dt);
                ClientsGrid.ItemsSource = dt.DefaultView;
                ClientsGrid.Tag = dt;
            }
        }

        private void SearchText_TextChanged(object sender, TextChangedEventArgs e)
        {
            var txt = SearchText.Text.Trim();
            if (ClientsGrid.Tag is DataTable dt)
            {
                var dv = dt.DefaultView;
                if (string.IsNullOrEmpty(txt))
                {
                    dv.RowFilter = string.Empty;
                }
                else
                {
                    // фильтр по Фамилия, Имя или Отчество
                    dv.RowFilter = string.Format("Фамилия LIKE '%{0}%' OR Имя LIKE '%{0}%' OR Отчество LIKE '%{0}%'", txt.Replace("'","''"));
                }
            }
        }

        private void CreateClient_Click(object sender, RoutedEventArgs e)
        {
            var win = new CreateClientWindow(_conn);
            win.Owner = this;
            if (win.ShowDialog() == true)
            {
                LoadClients();
            }
        }

        private void ClientsGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (ClientsGrid.SelectedItem is DataRowView drv)
            {
                if (drv.Row.Table.Columns.Contains("Ид_клиента"))
                {
                    var id = drv["Ид_клиента"];
                    if (int.TryParse(id.ToString(), out var clientId))
                    {
                        var win = new ClientWindow(_conn, clientId);
                        win.Owner = this;
                        win.Show();
                    }
                }
            }
        }
    }
}
