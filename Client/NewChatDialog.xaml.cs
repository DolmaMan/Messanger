using Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Client
{
    public partial class NewChatDialog : Window
    {
        private const string API_BASE_URL = "http://localhost:8080/api";
        private readonly HttpClient httpClient;
        private readonly int currentUserId;

        public NewChatDialog(HttpClient client, int userId)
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

                    if (contactList.Count > 0)
                    {
                        ContactsListBox.ItemsSource = contactList;
                    }
                    else
                    {
                        NoContactsText.Visibility = Visibility.Visible;
                        ContactsListBox.Visibility = Visibility.Collapsed;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading contacts: {ex.Message}");
            }
        }

        private void IsGroup_Changed(object sender, RoutedEventArgs e)
        {
            UpdateSelectionMode();
        }

        private void Contacts_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            UpdateSelectionMode();
        }

        private void UpdateSelectionMode()
        {
            var isGroup = IsGroupCheckBox.IsChecked == true;
            
            ContactsListBox.SelectionMode =
                isGroup ? SelectionMode.Multiple : SelectionMode.Single;
            
            var selectedCount = ContactsListBox.SelectedItems.Count;
            if (isGroup)
            {
                ChatNameTextBox.IsEnabled = true;
                SelectionHint.Text = $"Selected {selectedCount} contacts (minimum 2 for group)";
                CreateButton.IsEnabled = selectedCount >= 2;
            }
            else
            {
                if (selectedCount > 1)
                {
                    var lastSelected = ContactsListBox.SelectedItems[ContactsListBox.SelectedItems.Count - 1];
                    ContactsListBox.SelectedItems.Clear();
                    ContactsListBox.SelectedItems.Add(lastSelected);
                }
                ChatNameTextBox.IsEnabled = false;
                SelectionHint.Text = selectedCount == 1 ? "1 contact selected" : "Select 1 contact for private chat";
                CreateButton.IsEnabled = selectedCount == 1;
            }
        }

        private async void Create_Click(object sender, RoutedEventArgs e)
        {
            var chatName = ((bool)IsGroupCheckBox.IsChecked) ? ChatNameTextBox.Text.Trim() :
                ContactsListBox.SelectedItems.Cast<ContactItem>().First().Name;
            var selectedContacts = ContactsListBox.SelectedItems.Cast<ContactItem>().ToList();
            var isGroup = IsGroupCheckBox.IsChecked == true;

            if (string.IsNullOrEmpty(chatName))
            {
                SelectionHint.Text = "Please enter a chat name";
                return;
            }
            if (selectedContacts.Count == 0)
            {
                SelectionHint.Text = "Please select at least one contact";
                return;
            }
            if (isGroup && selectedContacts.Count < 2)
            {
                SelectionHint.Text = "Group chat requires at least 2 contacts";
                return;
            }
            if (!isGroup && selectedContacts.Count > 1)
            {
                SelectionHint.Text = "Private chat can only have 1 contact. Use group chat for multiple contacts.";
                return;
            }

            try
            {
                var userIds = new List<int> { currentUserId };
                userIds.AddRange(selectedContacts.Select(c => c.Id));

                var payload = new
                {
                    name = chatName,
                    userIds = userIds
                };

                var json = JsonSerializer.Serialize(payload);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await httpClient.PostAsync($"{API_BASE_URL}/chats", content);

                if (response.IsSuccessStatusCode)
                {
                    DialogResult = true;
                    Close();
                }
                else if (response.StatusCode == System.Net.HttpStatusCode.Conflict)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    var errorJson = JsonSerializer.Deserialize<JsonElement>(errorContent);

                    if (errorJson.TryGetProperty("existingChatId", out var chatIdElement))
                    {
                        var result = MessageBox.Show(
                            "Private chat with this user already exists.",
                            "Chat Exists");

                    }
                    else
                    {
                        SelectionHint.Text = "Private chat with this user already exists";
                    }
                }
                else
                {
                    MessageBox.Show("Failed to create chat");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error creating chat: {ex.Message}");
            }
        }



        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}