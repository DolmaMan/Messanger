using Client;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Client
{
    public partial class MainWindow : Window
    {
        private const string API_BASE_URL = "http://localhost:8080/api";
        private readonly HttpClient httpClient = new HttpClient();
        private int? currentUserId;
        private string currentUserName;
        private int? selectedChatId;
        private bool isRightClickSelection = false;
        private System.Threading.Timer messageRefreshTimer;

        private int? replyToMessageId;
        private int? editingMessageId;
        private int? forwardMessageId;
        private Dictionary<int, MessageItem> messageCache = new Dictionary<int, MessageItem>();

        public MainWindow()
        {
            InitializeComponent();
            CheckSession();

            ChatsListBox.PreviewMouseRightButtonDown += ChatsListBox_PreviewMouseRightButtonDown;
        }

        private void CheckSession()
        {
            var savedUserId = Properties.Settings.Default.UserId;
            var savedUserName = Properties.Settings.Default.UserName;

            if (savedUserId > 0 && !string.IsNullOrEmpty(savedUserName))
            {
                currentUserId = savedUserId;
                currentUserName = savedUserName;
                ShowChatView();
            }
        }

        private void ShowAuthView()
        {
            AuthView.Visibility = Visibility.Visible;
            ChatView.Visibility = Visibility.Collapsed;
        }

        private async void ShowChatView()
        {
            AuthView.Visibility = Visibility.Collapsed;
            ChatView.Visibility = Visibility.Visible;
            UserNameText.Text = currentUserName;

            await LoadChats();

            messageRefreshTimer = new System.Threading.Timer(async _ =>
            {
                await Dispatcher.InvokeAsync(async () => await LoadChats());
                if (selectedChatId.HasValue)
                {
                    await Dispatcher.InvokeAsync(async () => await LoadMessages(selectedChatId.Value));
                }
            }, null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));

        }

        private void ShowSignUp_Click(object sender, RoutedEventArgs e)
        {
            SignInPanel.Visibility = Visibility.Collapsed;
            SignUpPanel.Visibility = Visibility.Visible;
            AuthErrorText.Visibility = Visibility.Collapsed;
        }

        private void ShowSignIn_Click(object sender, RoutedEventArgs e)
        {
            SignUpPanel.Visibility = Visibility.Collapsed;
            SignInPanel.Visibility = Visibility.Visible;
            AuthErrorText.Visibility = Visibility.Collapsed;
        }

        private async void SignIn_Click(object sender, RoutedEventArgs e)
        {
            var login = LoginTextBox.Text.Trim();
            var password = PasswordBox.Password;

            if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(password))
            {
                ShowAuthError("Please fill in all fields");
                return;
            }

            try
            {
                var payload = new { login, password };
                var json = JsonSerializer.Serialize(payload);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await httpClient.PostAsync($"{API_BASE_URL}/users/login", content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    var result = JsonSerializer.Deserialize<JsonElement>(responseBody);
                    currentUserId = result.GetProperty("id").GetInt32();
                    currentUserName = result.GetProperty("name").GetString();

                    Properties.Settings.Default.UserId = currentUserId.Value;
                    Properties.Settings.Default.UserName = currentUserName;
                    Properties.Settings.Default.Save();

                    ShowChatView();
                }
                else
                {
                    ShowAuthError("Invalid credentials");
                }
            }
            catch (Exception ex)
            {
                ShowAuthError($"Error: {ex.Message}");
            }
        }

        private async void SignUp_Click(object sender, RoutedEventArgs e)
        {
            var name = NameTextBox.Text.Trim();
            var login = SignUpLoginTextBox.Text.Trim();
            var password = SignUpPasswordBox.Password;

            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(login) || string.IsNullOrEmpty(password))
            {
                ShowAuthError("Please fill in all fields");
                return;
            }

            try
            {
                var payload = new { name, login, password };
                var json = JsonSerializer.Serialize(payload);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await httpClient.PostAsync($"{API_BASE_URL}/users/register", content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    var result = JsonSerializer.Deserialize<JsonElement>(responseBody);
                    currentUserId = result.GetProperty("id").GetInt32();
                    currentUserName = name;

                    Properties.Settings.Default.UserId = currentUserId.Value;
                    Properties.Settings.Default.UserName = currentUserName;
                    Properties.Settings.Default.Save();

                    ShowChatView();
                }
                else
                {
                    ShowAuthError("Registration failed. Login might already exist.");
                }
            }
            catch (Exception ex)
            {
                ShowAuthError($"Error: {ex.Message}");
            }
        }

        private void ShowAuthError(string message)
        {
            AuthErrorText.Text = message;
            AuthErrorText.Visibility = Visibility.Visible;
        }

        private void Logout_Click(object sender, RoutedEventArgs e)
        {
            MessagesItemsControl.ItemsSource = null;

            Properties.Settings.Default.UserId = 0;
            Properties.Settings.Default.UserName = string.Empty;
            Properties.Settings.Default.Save();

            currentUserId = null;
            currentUserName = null;
            selectedChatId = null;

            messageRefreshTimer?.Dispose();

            ShowAuthView();
            SignInPanel.Visibility = Visibility.Visible;
            SignUpPanel.Visibility = Visibility.Collapsed;
            LoginTextBox.Clear();
            PasswordBox.Clear();
        }

        private async Task LoadChats()
        {
            try
            {
                var response = await httpClient.GetAsync($"{API_BASE_URL}/chats/user/{currentUserId}");
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<JsonElement>(json);
                    var chats = result.GetProperty("chats");

                    var chatList = new List<ChatItem>();
                    foreach (var chat in chats.EnumerateArray())
                    {
                        var chatItem = new ChatItem
                        {
                            Id = chat.GetProperty("id").GetInt32(),
                            Name = chat.GetProperty("name").GetString(),
                            CreatedAt = chat.GetProperty("createdAt").GetString(),
                            IsGroup = chat.GetProperty("isGroup").GetBoolean()
                        };

                        if (chat.TryGetProperty("lastMessage", out var lastMsg))
                        {
                            chatItem.LastMessage = lastMsg.GetString();
                        }

                        if (chat.TryGetProperty("lastMessageTime", out var lastTime))
                        {
                            chatItem.LastMessageTime = lastTime.GetString();
                        }

                        if (chat.TryGetProperty("lastMessageUser", out var lastUser))
                        {
                            chatItem.LastMessageUser = lastUser.GetString();
                        }

                        chatList.Add(chatItem);
                    }

                    LoadHintText.Visibility = chatList.Count > 0 ? Visibility.Collapsed : Visibility.Visible;

                    ChatsListBox.SelectionChanged -= Chat_SelectionChanged;
                    ChatsListBox.ItemsSource = chatList;
                    ChatsListBox.SelectionChanged += Chat_SelectionChanged;
                }
            }
            catch { }
        }

        private async void Chat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isRightClickSelection)
            {
                isRightClickSelection = false;
                return;
            }

            if (ChatsListBox.SelectedItem is ChatItem chat)
            {
                selectedChatId = chat.Id;
                ChatNameText.Text = chat.Name + (chat.IsGroup ? " (Group)" : "");
                SelectHintText.Visibility = Visibility.Collapsed;
                MessageInput.Visibility = Visibility.Visible;
                CancelAction();

                await LoadMessages(chat.Id);
                MessageTextBox.Focus();
            }
            else
            {
                ChatNameText.Text = String.Empty;
                SelectHintText.Visibility = Visibility.Visible;
                MessageInput.Visibility = Visibility.Collapsed;
                CancelAction();
            }
        }

        private async Task LoadMessages(int chatId)
        {
            try
            {
                var response = await httpClient.GetAsync($"{API_BASE_URL}/messages/chat/{chatId}");
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<JsonElement>(json);
                    var messages = result.GetProperty("messages");

                    var messageList = new ObservableCollection<MessageItem>();
                    messageCache.Clear();

                    foreach (var msg in messages.EnumerateArray())
                    {
                        var msgId = msg.GetProperty("id").GetInt32();
                        var userId = msg.GetProperty("userId").GetInt32();
                        var isMyMessage = userId == currentUserId;

                        var messageItem = new MessageItem
                        {
                            Id = msgId,
                            UserId = userId,
                            UserName = msg.GetProperty("userName").GetString(),
                            Message = msg.GetProperty("msg").GetString(),
                            SendDate = msg.GetProperty("sendDate").GetString(),
                            IsMyMessage = isMyMessage,
                            Background = isMyMessage ?
                                (Brush)FindResource("MyMessageBg") :
                                (Brush)FindResource("MessageBg"),
                            Alignment = isMyMessage ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                            ShowUserName = !isMyMessage ? Visibility.Visible : Visibility.Collapsed,
                            CanEdit = (isMyMessage && !msg.TryGetProperty("resendId", out _)) ? Visibility.Visible : Visibility.Collapsed,
                            CanDelete = (isMyMessage) ? Visibility.Visible : Visibility.Collapsed,
                            EditedVisibility = msg.TryGetProperty("editedAt", out _) ? Visibility.Visible : Visibility.Collapsed
                        };

                        if (msg.TryGetProperty("replyId", out var replyIdProp))
                        {
                            var replyId = replyIdProp.GetInt32();
                            await LoadReplyInfo(messageItem, replyId);
                        }

                        if (msg.TryGetProperty("resendId", out var resendIdProp))
                        {
                            messageItem.ForwardVisibility = Visibility.Visible;
                        }

                        messageCache[msgId] = messageItem;
                        messageList.Add(messageItem);
                    }
                    SelectHintText.Visibility = Visibility.Collapsed;
                    MessageInput.Visibility = Visibility.Visible;

                    MessagesItemsControl.ItemsSource = messageList;
                }
            }
            catch { }
        }

        private async Task LoadReplyInfo(MessageItem messageItem, int replyId)
        {
            try
            {
                var response = await httpClient.GetAsync($"{API_BASE_URL}/messages/{replyId}");
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    var replyMsg = JsonSerializer.Deserialize<JsonElement>(json);

                    messageItem.ReplyVisibility = Visibility.Visible;
                    messageItem.ReplyUserName = replyMsg.GetProperty("userName").GetString();
                    messageItem.ReplyText = replyMsg.GetProperty("msg").GetString();
                }
            }
            catch { }
        }

        private async void SendMessage_Click(object sender, RoutedEventArgs e)
        {
            await SendMessageAsync();
        }

        private async void MessageTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                ChatsListBox.SelectedItem = null;
                selectedChatId = null;
                MessagesItemsControl.ItemsSource = null;
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                e.Handled = true;
                await SendMessageAsync();
            }
            else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                e.Handled = true;
                MessageTextBox.Text += "\n";
                MessageTextBox.CaretIndex = MessageTextBox.Text.Length;
            }
        }

        private async Task SendMessageAsync()
        {
            if (!selectedChatId.HasValue || string.IsNullOrWhiteSpace(MessageTextBox.Text))
                return;

            try
            {
                if (editingMessageId.HasValue)
                {
                    // Edit message
                    var editPayload = new { msg = MessageTextBox.Text.Trim() };
                    var editJson = JsonSerializer.Serialize(editPayload);
                    var editContent = new StringContent(editJson, Encoding.UTF8, "application/json");

                    await httpClient.PutAsync($"{API_BASE_URL}/messages/{editingMessageId.Value}/edit", editContent);
                    CancelAction();
                }
                else
                {
                    // Send new message
                    var json = JsonSerializer.Serialize(
                        new
                        {
                            userId = currentUserId,
                            chatId = selectedChatId,
                            msg = MessageTextBox.Text.Trim(),
                            replyId = replyToMessageId == null ? 0 : replyToMessageId,
                            resendId = forwardMessageId == null ? 0 : forwardMessageId
                        });
                    var content = new StringContent(json, Encoding.UTF8, "application/json");

                    await httpClient.PostAsync($"{API_BASE_URL}/messages", content);
                    CancelAction();
                }

                MessageTextBox.Clear();
                await LoadChats();
                await LoadMessages(selectedChatId.Value);
            }
            catch { }
        }

        private void Reply_Click(object sender, RoutedEventArgs e)
        {
            var menuItem = sender as MenuItem;
            var message = menuItem?.Tag as MessageItem;
            if (message == null) return;

            replyToMessageId = message.Id;
            editingMessageId = null;
            forwardMessageId = null;

            ActionBar.Visibility = Visibility.Visible;
            ActionBarTitle.Text = "Reply to " + message.UserName + ":";
            ActionBarText.Text = message.Message;
            SendButton.Content = "Send";
            MessageTextBox.Focus();
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            var menuItem = sender as MenuItem;
            var message = menuItem?.Tag as MessageItem;
            if (message == null || !message.IsMyMessage) return;

            editingMessageId = message.Id;
            replyToMessageId = null;
            forwardMessageId = null;

            ActionBar.Visibility = Visibility.Visible;
            ActionBarTitle.Text = "Edit message:";
            ActionBarText.Text = message.Message;
            MessageTextBox.Text = message.Message;
            SendButton.Content = "Save";
            MessageTextBox.Focus();
            MessageTextBox.SelectAll();
        }

        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            var menuItem = sender as MenuItem;
            var message = menuItem?.Tag as MessageItem;
            if (message == null || !message.IsMyMessage) return;

            var result = MessageBox.Show("Delete this message?", "Confirm",
                MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    await httpClient.DeleteAsync($"{API_BASE_URL}/messages/{message.Id}/delete");
                    await LoadMessages(selectedChatId.Value);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error deleting message: {ex.Message}");
                }
            }
        }

        private async void Forward_Click(object sender, RoutedEventArgs e)
        {
            var menuItem = sender as MenuItem;
            var message = menuItem?.Tag as MessageItem;
            if (message == null) return;

            var dialog = new ForwardDialog(ChatsListBox.ItemsSource as List<ChatItem>);
            if (dialog.ShowDialog() == true && dialog.SelectedChatId.HasValue)
            {
                try
                {
                    var payload = new
                    {
                        userId = currentUserId,
                        chatId = dialog.SelectedChatId.Value,
                        msg = message.Message,
                        replyId = 0,
                        resendId = message.Id
                    };

                    var json = JsonSerializer.Serialize(payload);
                    var content = new StringContent(json, Encoding.UTF8, "application/json");

                    await httpClient.PostAsync($"{API_BASE_URL}/messages", content);
                    MessageBox.Show("Message forwarded!");
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error forwarding message: {ex.Message}");
                }
            }
        }

        private void CancelAction_Click(object sender, RoutedEventArgs e)
        {
            CancelAction();
        }

        private void CancelAction()
        {
            replyToMessageId = null;
            editingMessageId = null;
            forwardMessageId = null;
            ActionBar.Visibility = Visibility.Collapsed;
            SendButton.Content = "Send";
            MessageTextBox.Clear();
        }

        private async void NewChat_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new NewChatDialog(httpClient, currentUserId.Value);
            if (dialog.ShowDialog() == true)
            {
                await LoadChats();
            }
        }

        private void Contacts_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new ContactsDialog(httpClient, currentUserId.Value);
            dialog.ShowDialog();
        }

        private void MessageTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (selectedChatId.HasValue && ChatView.Visibility == Visibility.Visible)
            {
                //MessageTextBox.Focus();
            }
        }

        private void ChatsListBox_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var item = FindVisualParent<ListBoxItem>(e.OriginalSource as DependencyObject);

            if (item != null)
            {
                isRightClickSelection = true;
                item.IsSelected = true;
                item.Focus();
            }
        }

        private static T FindVisualParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject parentObject = VisualTreeHelper.GetParent(child);

            if (parentObject == null)
                return null;

            if (parentObject is T parent)
                return parent;

            return FindVisualParent<T>(parentObject);
        }

        private async void LeaveChat_Click(object sender, RoutedEventArgs e)
        {
            var menuItem = sender as MenuItem;
            var chat = menuItem?.Tag as ChatItem;

            if (chat == null) return;

            var result = MessageBox.Show(
                $"Are you sure you want to leave '{chat.Name}'?\nThis action cannot be undone.",
                "Leave Chat",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    var response = await httpClient.DeleteAsync(
                        $"{API_BASE_URL}/chats/{chat.Id}/leave/{currentUserId}");

                    if (response.IsSuccessStatusCode)
                    {
                        if (selectedChatId == chat.Id)
                        {
                            selectedChatId = null;
                            ChatsListBox.SelectedItem = null;
                            MessagesItemsControl.ItemsSource = null;
                            ChatNameText.Text = String.Empty;
                            SelectHintText.Visibility = Visibility.Visible;
                            MessageInput.Visibility = Visibility.Collapsed;
                        }

                        await LoadChats();
                    }
                }
                catch { }
            }
        }

        private async void ChatInfo_Click(object sender, RoutedEventArgs e)
        {
            var menuItem = sender as MenuItem;
            var chat = menuItem?.Tag as ChatItem;

            if (chat == null) return;

            try
            {
                var response = await httpClient.GetAsync($"{API_BASE_URL}/chats/{chat.Id}/members");

                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();
                    var result = JsonSerializer.Deserialize<JsonElement>(json);
                    var members = result.GetProperty("members");

                    string membersList = "";
                    foreach (var member in members.EnumerateArray())
                    {
                        string name = member.GetProperty("name").GetString();
                        string joinedAt = member.GetProperty("joinedAt").GetString();
                        membersList += $"• {name} (joined: {joinedAt})\n";
                    }

                    MessageBox.Show(
                        $"Chat Name: {chat.Name}\n" +
                        $"Type: {(chat.IsGroup ? "Group" : "Private")}\n" +
                        $"Created: {chat.CreatedAt}\n\n" +
                        $"Members:\n{membersList}",
                        "Chat Information",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            catch { }
        }
    }

    public class ChatItem
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string CreatedAt { get; set; }
        public bool IsGroup { get; set; }
        public string LastMessage { get; set; }
        public string LastMessageTime { get; set; }
        public string LastMessageUser { get; set; }

        // Для отображения
        public string DisplayLastMessage
        {
            get
            {
                if (string.IsNullOrEmpty(LastMessage))
                    return "No messages yet";

                if (LastMessage.Length > 40)
                    return LastMessage.Substring(0, 37) + "...";

                return LastMessage;
            }
        }

        public string DisplayLastMessageTime
        {
            get
            {
                if (string.IsNullOrEmpty(LastMessageTime))
                    return "";

                try
                {
                    var msgTime = DateTime.Parse(LastMessageTime);
                    var now = DateTime.Now;

                    if (msgTime.Date == now.Date)
                        return msgTime.ToString("HH:mm");
                    else if (msgTime.Date == now.AddDays(-1).Date)
                        return "Yesterday";
                    else if (msgTime.Year == now.Year)
                        return msgTime.ToString("MMM dd");
                    else
                        return msgTime.ToString("MM/dd/yy");
                }
                catch
                {
                    return LastMessageTime;
                }
            }
        }
    }


    public class MessageItem
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string UserName { get; set; }
        public string Message { get; set; }
        public string SendDate { get; set; }
        public bool IsMyMessage { get; set; }
        public Brush Background { get; set; }
        public HorizontalAlignment Alignment { get; set; }
        public Visibility ShowUserName { get; set; }
        public Visibility CanEdit { get; set; }
        public Visibility CanDelete { get; set; }
        public Visibility EditedVisibility { get; set; }

        // Reply
        public Visibility ReplyVisibility { get; set; } = Visibility.Collapsed;
        public string ReplyUserName { get; set; }
        public string ReplyText { get; set; }

        // Forward
        public Visibility ForwardVisibility { get; set; } = Visibility.Collapsed;
    }

    public class BoolToGroupTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return (bool)value ? "Group" : "Private";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}