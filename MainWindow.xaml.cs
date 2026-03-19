using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace NetworkAnalyzer
{
    public partial class MainWindow : Window
    {
        private List<string> urlHistory = new List<string>();

        public MainWindow()
        {
            InitializeComponent();
            LoadNetworkInterfaces();
        }

        private void LoadNetworkInterfaces()
        {
            try
            {
                var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(ni => ni.NetworkInterfaceType != NetworkInterfaceType.Loopback && 
                                 ni.OperationalStatus == OperationalStatus.Up)
                    .ToList();

                if (interfaces.Count == 0)
                {
                    StatusTextBlock.Text = "Не найдено активных сетевых интерфейсов.";
                    return;
                }

                InterfacesListBox.ItemsSource = interfaces;
                if (InterfacesListBox.Items.Count > 0)
                    InterfacesListBox.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки интерфейсов: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void InterfacesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (InterfacesListBox.SelectedItem is NetworkInterface ni)
            {
                try
                {
                    var ipProps = ni.GetIPProperties();
                    var ipv4Addr = ipProps.UnicastAddresses
                        .FirstOrDefault(addr => addr.Address.AddressFamily == AddressFamily.InterNetwork);

                    IpAddressBox.Text = ipv4Addr?.Address.ToString() ?? "Нет IPv4";
                    SubnetMaskBox.Text = ipv4Addr?.IPv4Mask?.ToString() ?? "—";

                    var macBytes = ni.GetPhysicalAddress().GetAddressBytes();
                    MacAddressBox.Text = macBytes.Length > 0 ? 
                        BitConverter.ToString(macBytes).Replace("-", ":") : "—";
                    
                    StatusBox.Text = ni.OperationalStatus.ToString();
                    

                    SpeedBox.Text = ni.Speed > 0 ? (ni.Speed / 1_000_000).ToString() : "—";
                    
                    InterfaceTypeBox.Text = ni.NetworkInterfaceType.ToString();
                }
                catch (Exception ex)
                {
                    StatusTextBlock.Text = $"Ошибка получения данных интерфейса: {ex.Message}";
                }
            }
        }


        private void ParseUrlButton_Click(object sender, RoutedEventArgs e)
        {
            string input = UrlInputTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(input))
            {
                StatusTextBlock.Text = "Введите URL.";
                return;
            }

            try
            {

                AnalysisResultPanel.Children.Clear();

                if (input.Contains(" ") || HasCyrillic(input) && !IsValidDomain(input))
                {
                    AddResultLine("Ошибка:", "Некорректный URL (содержит пробелы или недопустимые символы)");
                    StatusTextBlock.Text = "Ошибка парсинга";
                    return;
                }

                Uri uri;

                if (input.StartsWith("http://") || input.StartsWith("https://") || 
                    input.StartsWith("ftp://") || input.StartsWith("file://"))
                {
                    uri = new Uri(input);
                }
                else if (IsValidHostname(input) || IPAddress.TryParse(input, out _))
                {

                    uri = new Uri("http://" + input);
                }
                else
                {
                    AddResultLine("Ошибка:", "Не удалось определить протокол. Используйте http://, https:// или ftp://");
                    StatusTextBlock.Text = "Некорректный формат URL";
                    return;
                }

                DisplayUrlComponents(uri);
                AddToHistory(uri.ToString());
                StatusTextBlock.Text = "URL успешно распарсен.";
            }
            catch (UriFormatException)
            {
                AddResultLine("Ошибка:", "Невозможно распарсить введенную строку как URL");
                StatusTextBlock.Text = "Некорректный формат URL";
            }
            catch (Exception ex)
            {
                AddResultLine("Ошибка:", ex.Message);
                StatusTextBlock.Text = $"Ошибка: {ex.Message}";
            }
        }

        private void DisplayUrlComponents(Uri uri)
        {
            AddResultLine("Схема (протокол):", uri.Scheme);
            AddResultLine("Хост:", uri.Host);
            AddResultLine("Порт:", GetPort(uri));
            AddResultLine("Путь:", string.IsNullOrEmpty(uri.AbsolutePath) ? "/" : uri.AbsolutePath);
            AddResultLine("Параметры запроса:", string.IsNullOrEmpty(uri.Query) ? "—" : uri.Query);
            AddResultLine("Фрагмент:", string.IsNullOrEmpty(uri.Fragment) ? "—" : uri.Fragment);

            string addressType = GetAddressType(uri.Host);
            AddResultLine("Тип адреса:", addressType);

            if (IPAddress.TryParse(uri.Host, out IPAddress ip))
            {
                AddResultLine("IP-версия:", ip.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6");
            }
        }

        private string GetPort(Uri uri)
        {
            if (uri.Port == 80 && uri.Scheme == "http")
                return "80 (стандартный для HTTP)";
            if (uri.Port == 443 && uri.Scheme == "https")
                return "443 (стандартный для HTTPS)";
            if (uri.Port == 21 && uri.Scheme == "ftp")
                return "21 (стандартный для FTP)";
            return uri.Port.ToString();
        }


        private bool HasCyrillic(string text)
        {
            return Regex.IsMatch(text, @"\p{IsCyrillic}");
        }


        private bool IsValidDomain(string input)
        {
  
            return Regex.IsMatch(input, @"^[a-zA-Z0-9\u0400-\u04FF\.\-]+$");
        }


        private bool IsValidHostname(string input)
        {
            return Regex.IsMatch(input, @"^[a-zA-Z0-9\.\-]+$");
        }

        private string GetAddressType(string host)
        {
            if (IPAddress.TryParse(host, out IPAddress ip))
            {
                if (IPAddress.IsLoopback(ip))
                    return "Loopback (сам себе)";
                    
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    byte[] bytes = ip.GetAddressBytes();

                    if (bytes[0] == 10)
                        return "Локальный (10.0.0.0/8)";
                    if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                        return "Локальный (172.16.0.0/12)";
                    if (bytes[0] == 192 && bytes[1] == 168)
                        return "Локальный (192.168.0.0/16)";
                    if (bytes[0] == 169 && bytes[1] == 254)
                        return "Локальный (APIPA)";
                        
                    return "Публичный";
                }
                return "IPv6 адрес";
            }

            if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                return "Loopback (localhost)";
                
            return "Доменное имя";
        }

        private void AddResultLine(string label, string value)
        {
            var panel = new StackPanel { 
                Orientation = Orientation.Horizontal, 
                Margin = new Thickness(0, 2, 0, 2) 
            };
            
            panel.Children.Add(new TextBlock { 
                Text = label, 
                FontWeight = FontWeights.Bold, 
                Width = 150,
                TextWrapping = TextWrapping.NoWrap
            });
            
            panel.Children.Add(new TextBlock { 
                Text = string.IsNullOrEmpty(value) ? "—" : value, 
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 400
            });
            
            AnalysisResultPanel.Children.Add(panel);
        }

        private async void PingHostButton_Click(object sender, RoutedEventArgs e)
        {
            string host = UrlInputTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(host))
            {
                StatusTextBlock.Text = "Введите хост для ping.";
                return;
            }

            try
            {
                AnalysisResultPanel.Children.Clear();

                if (Uri.IsWellFormedUriString(host, UriKind.Absolute))
                {
                    var uri = new Uri(host);
                    host = uri.Host;
                }

                StatusTextBlock.Text = $"Выполняется ping для {host}...";
                
                var ping = new Ping();
                var reply = await ping.SendPingAsync(host, 3000);

                if (reply.Status == IPStatus.Success)
                {
                    AddResultLine("Ping:", $"Успешно (время: {reply.RoundtripTime} мс)");
                    AddResultLine("Адрес:", reply.Address.ToString());
                    AddResultLine("Статус:", reply.Status.ToString());
                }
                else
                {
                    AddResultLine("Ping:", $"Не удался");
                    AddResultLine("Статус:", reply.Status.ToString());
                    AddResultLine("Причина:", GetPingErrorDescription(reply.Status));
                }
                
                AddToHistory(host);
            }
            catch (PingException ex)
            {
                AddResultLine("Ошибка Ping:", "Хост недоступен или не отвечает");
                AddResultLine("Детали:", ex.InnerException?.Message ?? ex.Message);
                StatusTextBlock.Text = "Ошибка ping";
            }
            catch (Exception ex)
            {
                AddResultLine("Ошибка:", ex.Message);
                StatusTextBlock.Text = $"Ошибка: {ex.Message}";
            }
        }

        private string GetPingErrorDescription(IPStatus status)
        {
            switch (status)
            {
                case IPStatus.TimedOut:
                    return "Превышен таймаут ожидания";
                case IPStatus.DestinationHostUnreachable:
                    return "Хост недоступен";
                case IPStatus.DestinationNetworkUnreachable:
                    return "Сеть недоступна";
                case IPStatus.DestinationPortUnreachable:
                    return "Порт недоступен";
                case IPStatus.NoResources:
                    return "Недостаточно ресурсов";
                case IPStatus.BadOption:
                    return "Неверная опция";
                case IPStatus.BadRoute:
                    return "Неверный маршрут";
                case IPStatus.TtlExpired:
                    return "Превышен TTL";
                default:
                    return status.ToString();
            }
        }

        private async void GetDnsButton_Click(object sender, RoutedEventArgs e)
        {
            string host = UrlInputTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(host))
            {
                StatusTextBlock.Text = "Введите хост для получения DNS.";
                return;
            }

            try
            {
                AnalysisResultPanel.Children.Clear();

                if (Uri.IsWellFormedUriString(host, UriKind.Absolute))
                {
                    var uri = new Uri(host);
                    host = uri.Host;
                }

                StatusTextBlock.Text = $"Запрос DNS для {host}...";
                
                var hostEntry = await Dns.GetHostEntryAsync(host);

                AddResultLine("Каноническое имя:", hostEntry.HostName);
                
                var ipList = hostEntry.AddressList.Select(ip => ip.ToString()).ToList();
                AddResultLine("IP-адреса:", string.Join(", ", ipList));

                if (ipList.Count > 0)
                {
                    var ipTypes = hostEntry.AddressList.Select(ip => 
                        ip.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6").Distinct();
                    AddResultLine("Типы адресов:", string.Join(", ", ipTypes));
                }
                
                AddResultLine("Тип адреса:", GetAddressType(host));
                AddToHistory(host);
                StatusTextBlock.Text = "DNS информация получена";
            }
            catch (SocketException)
            {
                AddResultLine("DNS:", "Не удалось получить информацию (хост не найден)");
                StatusTextBlock.Text = "Хост не найден";
            }
            catch (Exception ex)
            {
                AddResultLine("Ошибка DNS:", ex.Message);
                StatusTextBlock.Text = $"Ошибка: {ex.Message}";
            }
        }

        private void AddToHistory(string url)
        {
            if (!urlHistory.Contains(url))
            {
                urlHistory.Insert(0, url);
                if (urlHistory.Count > 20)
                    urlHistory.RemoveAt(urlHistory.Count - 1);
                    
                HistoryListBox.ItemsSource = null;
                HistoryListBox.ItemsSource = urlHistory;
            }
        }

        private void HistoryListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (HistoryListBox.SelectedItem is string selected)
            {
                UrlInputTextBox.Text = selected;
                ParseUrlButton_Click(sender, e);
            }
        }

        private void ClearHistoryButton_Click(object sender, RoutedEventArgs e)
        {
            urlHistory.Clear();
            HistoryListBox.ItemsSource = null;
            StatusTextBlock.Text = "История очищена.";
        }
    }
}