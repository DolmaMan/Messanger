using Client;
using System.Collections.Generic;
using System.Windows;

namespace Client
{
    public partial class ForwardDialog : Window
    {
        public int? SelectedChatId { get; private set; }

        public ForwardDialog(IEnumerable<ChatItem> chats)
        {
            InitializeComponent();
            ChatsListBox.ItemsSource = chats;
        }

        private void Forward_Click(object sender, RoutedEventArgs e)
        {
            if (ChatsListBox.SelectedItem is ChatItem chat)
            {
                SelectedChatId = chat.Id;
                DialogResult = true;
                Close();
            }
            else
            {
                MessageBox.Show("Please select a chat");
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}