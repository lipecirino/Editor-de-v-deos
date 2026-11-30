Imports System.Windows.Input
Imports System.IO
Imports FFMpegCore

Class Application

    ' Application-level events, such as Startup, Exit, and DispatcherUnhandledException
    ' can be handled in this file.

    Protected Overrides Sub OnStartup(e As StartupEventArgs)
        MyBase.OnStartup(e)
        ' Todos os ffmpeg/ffprobe abertos pelo app ficam presos a ele e morrem junto quando ele fecha
        ProcessosFilhos.Iniciar()
        Tema.Iniciar()
        GlobalFFOptions.Configure(New FFOptions With {
            .BinaryFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg")
        })
        EventManager.RegisterClassHandler(GetType(Window), Window.PreviewKeyDownEvent, New KeyEventHandler(AddressOf GlobalWindow_PreviewKeyDown), True)
    End Sub

    Private Sub GlobalWindow_PreviewKeyDown(sender As Object, e As KeyEventArgs)
        Dim mainWindow = TryCast(Current.MainWindow, MainWindow)
        If mainWindow Is Nothing Then Return

        ' Atalhos do player só valem na janela principal e na cronoanálise flutuante;
        ' em diálogos (exportar, atalhos, confirmações) as teclas ficam com o próprio diálogo
        If Not (TypeOf sender Is MainWindow OrElse TypeOf sender Is CronoPanelWindow) Then Return

        If mainWindow.HandleGlobalPreviewKeyDown(e) Then
            e.Handled = True
        End If
    End Sub

End Class
