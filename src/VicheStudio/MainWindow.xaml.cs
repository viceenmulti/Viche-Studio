using System.Windows;
using System.Windows.Controls;

namespace VicheStudio;

public partial class MainWindow : Window
{
    private bool _isRecording;

    public MainWindow()
    {
        InitializeComponent();
    }

    private void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        // Recording engine will be connected in the next development stage.
        _isRecording = !_isRecording;
        StatusText.Text = _isRecording
            ? "Motor de grabación todavía no conectado"
            : "Listo para configurar";

        RecordButton.Content = _isRecording
            ? "●  Detener (demo)"
            : "●  Iniciar grabación";

        PauseButton.IsEnabled = false;
    }
}
