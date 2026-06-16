using System;
using System.Data;
using System.Data.SqlClient;
using System.Windows;

namespace neiro
{
    public partial class CreateClientWindow : Window
    {
        private string _conn;
        public CreateClientWindow(string connectionString)
        {
            InitializeComponent();
            _conn = connectionString;
            LoadGenders();
        }

        private void LoadGenders()
        {
            using (var c = new SqlConnection(_conn))
            using (var cmd = new SqlCommand("SELECT Ид_пола, Название FROM Пол", c))
            {
                var dt = new DataTable();
                var da = new SqlDataAdapter(cmd);
                da.Fill(dt);
                GenderCombo.ItemsSource = dt.DefaultView;
                GenderCombo.DisplayMemberPath = "Название";
                GenderCombo.SelectedValuePath = "Ид_пола";
                if (dt.Rows.Count > 0)
                {
                    GenderCombo.SelectedIndex = 0;
                }
            }
        }

        private void Create_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(LastName.Text) || string.IsNullOrWhiteSpace(FirstName.Text))
            {
                MessageBox.Show("Введите имя и фамилию.");
                return;
            }

            var loginCtrl = this.FindName("LoginText") as System.Windows.Controls.TextBox;
            var pwdCtrl = this.FindName("PasswordBox") as System.Windows.Controls.PasswordBox;

            string loginValue = loginCtrl?.Text;
            string pwdValue = pwdCtrl?.Password;

            if (string.IsNullOrWhiteSpace(loginValue) || string.IsNullOrWhiteSpace(pwdValue))
            {
                MessageBox.Show("Введите логин и пароль для клиента.");
                return;
            }

            int selectedGenderId = 1;
            if (GenderCombo.SelectedValue != null)
            {
                int.TryParse(GenderCombo.SelectedValue.ToString(), out selectedGenderId);
            }

            var room = string.IsNullOrWhiteSpace(RoomNumber.Text) ? null : RoomNumber.Text.Trim();
            var phone = string.IsNullOrWhiteSpace(PhoneNumber.Text) ? null : PhoneNumber.Text.Trim();
            var login = loginValue.Trim();
            var pwd = pwdValue;

            using (var c = new SqlConnection(_conn))
            {
                c.Open();
                using (var tran = c.BeginTransaction())
                {
                    try
                    {
                        using (var chk = new SqlCommand("SELECT CASE WHEN EXISTS(SELECT 1 FROM Логин_пароль WHERE Логин=@l) OR EXISTS(SELECT 1 FROM Логин_пароль_клиент WHERE Логин=@l) THEN 1 ELSE 0 END", c, tran))
                        {
                            chk.Parameters.AddWithValue("@l", login);
                            var exists = Convert.ToInt32(chk.ExecuteScalar());
                            if (exists == 1)
                            {
                                MessageBox.Show("Логин уже используется. Выберите другой логин.");
                                tran.Rollback();
                                return;
                            }
                        }

                        int clientId;
                        using (var cmd = new SqlCommand("INSERT INTO Клиент (Фамилия, Имя, Отчество, Ид_пола) VALUES (@ln,@fn,@pat,@gender); SELECT CAST(SCOPE_IDENTITY() AS int);", c, tran))
                        {
                            cmd.Parameters.AddWithValue("@ln", LastName.Text.Trim());
                            cmd.Parameters.AddWithValue("@fn", FirstName.Text.Trim());
                            cmd.Parameters.AddWithValue("@pat", string.IsNullOrWhiteSpace(Patronymic.Text) ? (object)DBNull.Value : Patronymic.Text.Trim());
                            cmd.Parameters.AddWithValue("@gender", selectedGenderId);
                            clientId = (int)cmd.ExecuteScalar();
                        }

                        if (!string.IsNullOrEmpty(room))
                        {
                            int roomId;
                            using (var cmd = new SqlCommand("SELECT Ид_номера FROM Номер WHERE Номер = @num", c, tran))
                            {
                                cmd.Parameters.AddWithValue("@num", room);
                                var res = cmd.ExecuteScalar();
                                if (res != null && res != DBNull.Value)
                                {
                                    roomId = Convert.ToInt32(res);
                                }
                                else
                                {
                                    using (var cmdIns = new SqlCommand("INSERT INTO Номер (Номер) VALUES (@num); SELECT CAST(SCOPE_IDENTITY() AS int);", c, tran))
                                    {
                                        cmdIns.Parameters.AddWithValue("@num", room);
                                        roomId = (int)cmdIns.ExecuteScalar();
                                    }
                                }
                            }

                            using (var cmd = new SqlCommand("INSERT INTO Номер_клиент (Ид_номера, Ид_клиента) VALUES (@nid, @cid)", c, tran))
                            {
                                cmd.Parameters.AddWithValue("@nid", roomId);
                                cmd.Parameters.AddWithValue("@cid", clientId);
                                cmd.ExecuteNonQuery();
                            }
                        }

                        // проверяет самый последний Ид_номер_телефона и добавляет новый номер с Ид_номер_телефона + 1
                        if (!string.IsNullOrEmpty(phone))
                        {
                            int phoneId = 1;
                            using (var cmd = new SqlCommand("SELECT ISNULL(MAX(Ид_номер_телефона), 0) + 1 FROM Номер_телефона", c, tran))
                            {
                                phoneId = (int)cmd.ExecuteScalar();
                            }

                            using (var cmd = new SqlCommand("INSERT INTO Номер_телефона (Ид_клиента, Номер_телефона) VALUES (@cid, @phone)", c, tran))
                            {
                                cmd.Parameters.AddWithValue("@pid", phoneId);
                                cmd.Parameters.AddWithValue("@cid", clientId);
                                cmd.Parameters.AddWithValue("@phone", phone);
                                cmd.ExecuteNonQuery();
                            }
                        }

                        // вставка логина и пароля для клиента в Логин_пароль_клиент
                        int loginId;
                        using (var cmd = new SqlCommand("SELECT ISNULL(MAX(Ид_логин_пароль_клиент), 0) + 1 FROM Логин_пароль_клиент", c, tran))
                        {
                            loginId = (int)cmd.ExecuteScalar();
                        }

                        using (var cmd = new SqlCommand("INSERT INTO Логин_пароль_клиент (Ид_клиента, Логин, Пароль) VALUES (@cid, @login, @pass)", c, tran))
                        {
                            cmd.Parameters.AddWithValue("@id", loginId);
                            cmd.Parameters.AddWithValue("@cid", clientId);
                            cmd.Parameters.AddWithValue("@login", login);
                            cmd.Parameters.AddWithValue("@pass", pwd);
                            cmd.ExecuteNonQuery();
                        }

                        tran.Commit();
                        MessageBox.Show("Клиент успешно создан.");
                        this.DialogResult = true;
                        this.Close();
                    }
                    catch (Exception ex)
                    {
                        tran.Rollback();
                        MessageBox.Show("Ошибка при создании клиента: " + ex.Message);
                    }
                }
            }
        }
    }
}