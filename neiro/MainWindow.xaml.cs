using System;
using System.Data;
using System.Data.SqlClient;
using System.Windows;

namespace neiro
{
    /// <summary>
    /// Логика взаимодействия для MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private string _connectionString = @"Server=.\SQLEXPRESS;Database=sanatoriii;Integrated Security=true;";

        public MainWindow()
        {
            InitializeComponent();
        }

        private void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            var login = LoginTextBox.Text.Trim();
            var password = PasswordBox.Password;

            if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(password))
            {
                StatusTextBlock.Text = "Введите логин и пароль.";
                return;
            }

            try
            {
                using (var conn = new SqlConnection(_connectionString))
                {
                    conn.Open();

                    using (var cmd = new SqlCommand("SELECT Ид_логин_пароль_клиент, Ид_клиента FROM Логин_пароль_клиент WHERE Логин=@login AND Пароль=@pass", conn))
                    {
                        cmd.Parameters.AddWithValue("@login", login);
                        cmd.Parameters.AddWithValue("@pass", password);

                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                var clientId = reader.GetInt32(1);
                                var win = new ClientWindow(_connectionString, clientId);
                                win.Show();
                                this.Close();
                                return;
                            }
                        }
                    }

                    using (var cmd = new SqlCommand("SELECT Ид_логин_пароль, Ид_работника, Ид_специальности FROM Логин_пароль WHERE Логин=@login AND Пароль=@pass", conn))
                    {
                        cmd.Parameters.AddWithValue("@login", login);
                        cmd.Parameters.AddWithValue("@pass", password);

                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                var loginId = reader.GetInt32(0);
                                var workerId = reader.GetInt32(1);
                                var specId = reader.GetInt32(2);

                                // проверка кода специальности для определения роли
                                if (specId == 1)
                                {
                                    var win = new AdminWindow(_connectionString);
                                    win.Show();
                                    this.Close();
                                    return;
                                }
                                else
                                {
                                    var win = new WorkerWindow(_connectionString, workerId);
                                    win.Show();
                                    this.Close();
                                    return;
                                }
                            }
                        }
                    }
                }
                StatusTextBlock.Text = "Неверный логин или пароль.";
            }
            catch (Exception ex)
            {
                StatusTextBlock.Text = "Ошибка подключения: " + ex.Message;
            }
        }
    }
}
