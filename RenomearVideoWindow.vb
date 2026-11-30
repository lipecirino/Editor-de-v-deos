Imports System.IO
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media

' Diálogo simples para renomear (temporariamente) um vídeo, respeitando as regras de nome de arquivo do Windows
Public Class RenomearVideoWindow
    Inherits Window

    Private ReadOnly txtNome As TextBox
    Private ReadOnly lblErro As TextBlock
    Private ReadOnly btnOk As Button
    Private ReadOnly _validadorExtra As Func(Of String, String)

    Private Shared ReadOnly Reservados As String() = {"CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"}

    Public ReadOnly Property NovoNome As String
        Get
            Return txtNome.Text.Trim()
        End Get
    End Property

    Public Sub New(nomeAtual As String, Optional titulo As String = "Renomear vídeo",
                   Optional descricao As String = "Novo nome (só vale na tela e na exportação; o arquivo original não é alterado):",
                   Optional validadorExtra As Func(Of String, String) = Nothing)
        _validadorExtra = validadorExtra
        Title = titulo
        Width = 420
        SizeToContent = SizeToContent.Height
        ResizeMode = ResizeMode.NoResize
        WindowStartupLocation = WindowStartupLocation.CenterOwner
        ShowInTaskbar = False

        Dim painel As New StackPanel() With {.Margin = New Thickness(16)}
        painel.Children.Add(New TextBlock() With {
            .Text = descricao,
            .TextWrapping = TextWrapping.Wrap, .Margin = New Thickness(0, 0, 0, 8)})

        txtNome = New TextBox() With {.Text = nomeAtual, .Padding = New Thickness(4), .MaxLength = 200}
        AddHandler txtNome.TextChanged, AddressOf Validar
        painel.Children.Add(txtNome)

        lblErro = New TextBlock() With {.Foreground = Brushes.Firebrick, .TextWrapping = TextWrapping.Wrap,
                                        .Margin = New Thickness(0, 6, 0, 0), .MinHeight = 18}
        painel.Children.Add(lblErro)

        Dim botoes As New StackPanel() With {.Orientation = Orientation.Horizontal,
            .HorizontalAlignment = HorizontalAlignment.Right, .Margin = New Thickness(0, 10, 0, 0)}
        btnOk = New Button() With {.Content = "Renomear", .Padding = New Thickness(14, 4, 14, 4), .IsDefault = True}
        Dim btnCancelar As New Button() With {.Content = "Cancelar", .Padding = New Thickness(14, 4, 14, 4),
            .Margin = New Thickness(8, 0, 0, 0), .IsCancel = True}
        AddHandler btnOk.Click, Sub() DialogResult = True
        botoes.Children.Add(btnOk)
        botoes.Children.Add(btnCancelar)
        painel.Children.Add(botoes)

        Content = painel
        AddHandler Loaded, Sub()
                               txtNome.Focus()
                               txtNome.SelectAll()
                           End Sub
        Validar(Nothing, Nothing)
    End Sub

    Private Sub Validar(sender As Object, e As TextChangedEventArgs)
        Dim erro As String = ValidarNome(txtNome.Text)
        If String.IsNullOrEmpty(erro) AndAlso _validadorExtra IsNot Nothing Then erro = _validadorExtra(txtNome.Text.Trim())
        lblErro.Text = erro
        btnOk.IsEnabled = String.IsNullOrEmpty(erro)
    End Sub

    ' Vazio é válido (restaura o nome original)
    Public Shared Function ValidarNome(texto As String) As String
        Dim nome As String = If(texto, "").Trim()
        If nome.Length = 0 Then Return ""

        Dim invalidos = Path.GetInvalidFileNameChars()
        Dim achados As New List(Of Char)()
        For Each c In nome
            If (Array.IndexOf(invalidos, c) >= 0 OrElse AscW(c) < 32) AndAlso Not achados.Contains(c) Then achados.Add(c)
        Next
        If achados.Count > 0 Then
            Return "Caracteres não permitidos: " & String.Join(" ", achados.Where(Function(c) AscW(c) >= 32)) & "  ( \ / : * ? "" < > | )"
        End If
        If nome.EndsWith(".") Then Return "O nome não pode terminar com ponto."

        Dim semExt As String = nome.Split("."c)(0).Trim().ToUpperInvariant()
        If Array.IndexOf(Reservados, semExt) >= 0 Then Return $"""{semExt}"" é um nome reservado do Windows."
        Return ""
    End Function

    Protected Overrides Sub OnPreviewKeyDown(e As KeyEventArgs)
        MyBase.OnPreviewKeyDown(e)
        If e.Key = Key.Escape Then DialogResult = False
    End Sub
End Class
