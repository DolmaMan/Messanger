using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Client
{
    public partial class ContactsDialog : Window
    {
        private const string API_BASE_URL = "http://localhost:8080/api";
        private readonly HttpClient httpClient;
        private readonly int currentUserId;

        public ContactsDialog(HttpClient client, int userId)
        {
            InitializeComponent();
            httpClient = client;
            currentUserId = userId;
            LoadContacts();
        }

        private async void LoadContacts()
        {
            try
            {
                var response = await httpClient.GetAsync($"{API_BASE_URL}/contacts/{currentUserId}");
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<JsonElement>(json);
                    var contacts = result.GetProperty("contacts");

                    var contactList = new List<ContactItem>();
                    foreach (var contact in contacts.EnumerateArray())
                    {
                        contactList.Add(new ContactItem
                        {
                            Id = contact.GetProperty("id").GetInt32(),
                            Name = contact.GetProperty("name").GetString(),
                            Login = contact.GetProperty("login").GetString()
                        });
                    }

                    ContactsListBox.ItemsSource = contactList;

                    if (contactList.Count == 0)
                    {
                        NoContactsText.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        NoContactsText.Visibility = Visibility.Collapsed;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading contacts: {ex.Message}");
            }
        }

        private async void Search_Click(object sender, RoutedEventArgs e)
        {
            var searchTerm = SearchTextBox.Text.Trim();
            if (string.IsNullOrEmpty(searchTerm))
            {
                MessageBox.Show("Please enter a search term");
                return;
            }

            try
            {
                var response = await httpClient.GetAsync($"{API_BASE_URL}/users/search/{searchTerm}");
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<JsonElement>(json);
                    var users = result.GetProperty("users");

                    var userList = new List<ContactItem>();
                    foreach (var user in users.EnumerateArray())
                    {
                        var userId = user.GetProperty("id").GetInt32();
                        if (userId != currentUserId) // Don't show current user
                        {
                            userList.Add(new ContactItem
                            {
                                Id = userId,
                                Name = user.GetProperty("name").GetString(),
                                Login = user.GetProperty("login").GetString()
                            });
                        }
                    }

                    SearchResultsListBox.ItemsSource = userList;
                    SearchHintText.Visibility = userList.Count > 0 ? Visibility.Collapsed : Visibility.Visible;

                    if (userList.Count == 0)
                    {
                        SearchHintText.Text = "No users found";
                    }
                }
            }
            catch (Exception ex)
            {
                //MessageBox.Show($"Error searching: {ex.Message}");
            }
        }

        private async void AddContact_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var contact = button?.Tag as ContactItem;
            if (contact == null) return;

            try
            {
                var payload = new
                {
                    userId1 = currentUserId,
                    userId2 = contact.Id
                };

                var json = JsonSerializer.Serialize(payload);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await httpClient.PostAsync($"{API_BASE_URL}/contacts", content);
                if (response.IsSuccessStatusCode)
                {
                    MessageBox.Show($"{contact.Name} added to contacts!");
                    LoadContacts();
                    SearchTextBox.Clear();
                    SearchResultsListBox.ItemsSource = null;
                    SearchHintText.Visibility = Visibility.Visible;
                    SearchHintText.Text = "Search for users to add as contacts";
                }
                else
                {
                    MessageBox.Show("Could not add contact. Already added or error occurred.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error adding contact: {ex.Message}");
            }
        }

        private async void RemoveContact_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var contact = button?.Tag as ContactItem;
            if (contact == null) return;

            var result = MessageBox.Show($"Remove {contact.Name} from contacts?",
                "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    var response = await httpClient.DeleteAsync(
                        $"{API_BASE_URL}/contacts/{currentUserId}/{contact.Id}");

                    if (response.IsSuccessStatusCode)
                    {
                        LoadContacts();
                    }
                    else
                    {
                        MessageBox.Show("Could not remove contact");
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error removing contact: {ex.Message}");
                }
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }

    public class ContactItem
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Login { get; set; }
    }
}