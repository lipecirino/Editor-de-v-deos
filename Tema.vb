Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text.Json
Imports System.Windows.Interop
Imports System.Windows.Media

' Tema claro/escuro. Os pincéis "Cor..." do Application.xaml têm a cor trocada no lugar,
' então tudo que os usa (XAML e código) muda junto. A escolha fica salva em tema.json
' (AppData) e é lida na inicialização.
Public Module Tema
    Private Class Preferencia
        Public Property Escuro As Boolean
    End Class

    ' chave, claro, escuro (ARGB)
    Private ReadOnly Cores As Tuple(Of String, UInteger, UInteger)() = {
        New Tuple(Of String, UInteger, UInteger)("CorAzul", &HFF007AFFUI, &HFF0A84FFUI),
        New Tuple(Of String, UInteger, UInteger)("CorAzulClaro", &HFFE5F1FFUI, &HFF0F2A47UI),
        New Tuple(Of String, UInteger, UInteger)("CorVerde", &HFF34C759UI, &HFF30D158UI),
        New Tuple(Of String, UInteger, UInteger)("CorVerdeClaro", &HFFE3F6E8UI, &HFF12301BUI),
        New Tuple(Of String, UInteger, UInteger)("CorLaranja", &HFFFF9500UI, &HFFFF9F0AUI),
        New Tuple(Of String, UInteger, UInteger)("CorLaranjaClaro", &HFFFFF4E5UI, &HFF3A2A0EUI),
        New Tuple(Of String, UInteger, UInteger)("CorVermelho", &HFFFF3B30UI, &HFFFF453AUI),
        New Tuple(Of String, UInteger, UInteger)("CorVermelhoClaro", &HFFFFEBEAUI, &HFF3D1B19UI),
        New Tuple(Of String, UInteger, UInteger)("CorTexto", &HFF1D1D1FUI, &HFFF5F5F7UI),
        New Tuple(Of String, UInteger, UInteger)("CorTextoMedio", &HFF3A3A3CUI, &HFFD1D1D6UI),
        New Tuple(Of String, UInteger, UInteger)("CorTextoSecundario", &HFF86868BUI, &HFF98989DUI),
        New Tuple(Of String, UInteger, UInteger)("CorCinza", &HFF8E8E93UI, &HFF8E8E93UI),
        New Tuple(Of String, UInteger, UInteger)("CorCinzaClaro", &HFFAEAEB2UI, &HFF636366UI),
        New Tuple(Of String, UInteger, UInteger)("CorCinzaDesativado", &HFFC7C7CCUI, &HFF545458UI),
        New Tuple(Of String, UInteger, UInteger)("CorBordaForte", &HFFD1D1D6UI, &HFF48484AUI),
        New Tuple(Of String, UInteger, UInteger)("CorBorda", &HFFE5E5EAUI, &HFF38383AUI),
        New Tuple(Of String, UInteger, UInteger)("CorBotaoFundo", &HFFE9E9EEUI, &HFF3A3A3CUI),
        New Tuple(Of String, UInteger, UInteger)("CorFundoCinza", &HFFF2F2F7UI, &HFF343436UI),
        New Tuple(Of String, UInteger, UInteger)("CorFundoJanela", &HFFF5F5F7UI, &HFF1C1C1EUI),
        New Tuple(Of String, UInteger, UInteger)("CorCartao", &HFFFFFFFFUI, &HFF2C2C2EUI),
        New Tuple(Of String, UInteger, UInteger)("CorHover", &HFFE8E8EDUI, &HFF48484AUI),
        New Tuple(Of String, UInteger, UInteger)("CorFundoSuave", &HFFFAFAFCUI, &HFF242426UI),
        New Tuple(Of String, UInteger, UInteger)("CorSegmentoApagado", &HFFEEEEF1UI, &HFF3A3A3CUI),
        New Tuple(Of String, UInteger, UInteger)("CorLacunaTimeline", &HFFF1F1F4UI, &HFF333335UI),
        New Tuple(Of String, UInteger, UInteger)("CorGrade", &HFFECECF1UI, &HFF3A3A3CUI)}

    Private ReadOnly Caminho As String = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EditorDeVideos", "tema.json")

    Public Property Escuro As Boolean

    <DllImport("dwmapi.dll")>
    Private Function DwmSetWindowAttribute(hwnd As IntPtr, attr As Integer, ByRef valor As Integer, tamanho As Integer) As Integer
    End Function

    ' Chamar na inicialização: lê a preferência salva e aplica o tema
    Public Sub Iniciar()
        Try
            If File.Exists(Caminho) Then
                Dim p = JsonSerializer.Deserialize(Of Preferencia)(File.ReadAllText(Caminho),
                    New JsonSerializerOptions() With {.PropertyNameCaseInsensitive = True})
                Escuro = p IsNot Nothing AndAlso p.Escuro
            End If
        Catch ex As Exception
            Debug.WriteLine($"Erro ao carregar o tema: {ex.Message}")
        End Try
        Aplicar()
        ' Janelas abertas depois (diálogos) também ganham a barra de título no tema atual
        EventManager.RegisterClassHandler(GetType(Window), FrameworkElement.LoadedEvent,
            New RoutedEventHandler(Sub(s, e) BarraDeTitulo(DirectCast(s, Window))))
    End Sub

    Public Sub Alternar()
        Escuro = Not Escuro
        Aplicar()
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(Caminho))
            File.WriteAllText(Caminho, JsonSerializer.Serialize(New Preferencia With {.Escuro = Escuro}))
        Catch ex As Exception
            Debug.WriteLine($"Erro ao salvar o tema: {ex.Message}")
        End Try
    End Sub

    Private Sub Aplicar()
        Dim recursos = System.Windows.Application.Current.Resources
        For Each c In Cores
            Dim valor = If(Escuro, c.Item3, c.Item2)
            Dim cor = Color.FromArgb(CByte(valor >> 24), CByte((valor >> 16) And &HFFUI), CByte((valor >> 8) And &HFFUI), CByte(valor And &HFFUI))
            Dim pincel = TryCast(recursos(c.Item1), SolidColorBrush)
            If pincel Is Nothing Then Continue For
            If pincel.IsFrozen Then
                recursos(c.Item1) = New SolidColorBrush(cor)
            Else
                pincel.Color = cor
            End If
        Next
        For Each w As Window In System.Windows.Application.Current.Windows
            BarraDeTitulo(w)
        Next
    End Sub

    Private Sub BarraDeTitulo(w As Window)
        Try
            Dim h = New WindowInteropHelper(w).Handle
            If h = IntPtr.Zero Then Return
            Dim v As Integer = If(Escuro, 1, 0)
            DwmSetWindowAttribute(h, 20, v, 4)
        Catch
        End Try
    End Sub
End Module
