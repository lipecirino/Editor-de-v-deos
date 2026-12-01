Imports System.Windows.Media
Imports System.Windows.Shapes

' Barra de uma ponta a outra do monitor com uma bolinha que percorre a tela na velocidade linear (mm/s)
' calculada na cronoanálise, para dar noção do movimento. A escala usa 96 DPI nominais (1 mm = 96/25,4 px),
' então é uma aproximação do tamanho físico: o Windows não informa a medida real do monitor.
Friend Class VelocidadeLinearWindow
    Inherits Window

    Private Const PxPorMm As Double = 96.0 / 25.4
    Private Const Diametro As Double = 28

    Private ReadOnly _tela As Canvas
    Private ReadOnly _bola As Ellipse
    Private ReadOnly _trilho As Border
    Private ReadOnly _rotulo As TextBlock
    Private ReadOnly _cronometro As New Stopwatch()
    Private _velocidadeMmS As Double
    Private _posicaoBase As Double      ' posição (px) no instante em que a velocidade foi trocada
    Private _largura As Double

    Public Sub New()
        _largura = SystemParameters.PrimaryScreenWidth
        WindowStyle = WindowStyle.None
        ResizeMode = ResizeMode.NoResize
        ShowInTaskbar = False
        Topmost = True
        AllowsTransparency = True
        Background = Paleta.ComAlfa(Paleta.Texto, 215)
        Width = _largura
        Height = 200
        Left = 0
        Top = SystemParameters.PrimaryScreenHeight - Height - 60

        _tela = New Canvas() With {.ClipToBounds = True}
        _trilho = New Border() With {.Height = 6, .Width = _largura - 80, .CornerRadius = New CornerRadius(3),
                                     .Background = Paleta.ComAlfa(Brushes.White, 70)}
        Canvas.SetLeft(_trilho, 40)
        Canvas.SetTop(_trilho, 66)
        _tela.Children.Add(_trilho)

        _bola = New Ellipse() With {.Width = Diametro, .Height = Diametro, .Fill = Paleta.Azul,
                                    .Stroke = Brushes.White, .StrokeThickness = 2}
        Canvas.SetTop(_bola, 69 - Diametro / 2)
        _tela.Children.Add(_bola)

        _rotulo = New TextBlock() With {.Foreground = Brushes.White, .FontSize = 15, .FontWeight = FontWeights.SemiBold}
        Canvas.SetLeft(_rotulo, 40)
        Canvas.SetTop(_rotulo, 14)
        _tela.Children.Add(_rotulo)

        Dim dica = New TextBlock() With {.Foreground = Paleta.ComAlfa(Brushes.White, 170), .FontSize = 12,
                                         .Text = "Largura = monitor inteiro  ·  Esc ou clique para fechar"}
        Canvas.SetRight(dica, 40)
        Canvas.SetTop(dica, 17)
        _tela.Children.Add(dica)

        DesenharRegua()
        Content = _tela
        AtualizarRotulo()
        AddHandler MouseLeftButtonDown, Sub() Close()
        AddHandler KeyDown, Sub(s, e) If e.Key = Key.Escape Then Close()
        AddHandler Loaded, Sub()
                               _cronometro.Restart()
                               AddHandler CompositionTarget.Rendering, AddressOf Quadro
                           End Sub
        AddHandler Closed, Sub() RemoveHandler CompositionTarget.Rendering, AddressOf Quadro
    End Sub

    ' Velocidade linear em mm/s; pode ser trocada com a janela aberta (a bolinha mantém a posição)
    Public Property VelocidadeMmS As Double
        Get
            Return _velocidadeMmS
        End Get
        Set(value As Double)
            _posicaoBase = Posicao()
            _cronometro.Restart()
            _velocidadeMmS = value
            AtualizarRotulo()
        End Set
    End Property

    Private ReadOnly Property Percurso As Double
        Get
            Return Math.Max(1, _largura - 40 * 2 - Diametro)
        End Get
    End Property

    ' Posição (px) ao longo do percurso; ao chegar ao fim volta ao começo
    Private Function Posicao() As Double
        Dim p = _posicaoBase + _velocidadeMmS * PxPorMm * _cronometro.Elapsed.TotalSeconds
        Return p Mod Percurso
    End Function

    Private Sub Quadro(sender As Object, e As EventArgs)
        Canvas.SetLeft(_bola, 40 + Posicao())
    End Sub

    ' Régua sob a barra: o zero fica no centro da bolinha na largada; risco a cada 10 mm, médio a cada 50 mm
    ' e número a cada 100 mm (em cm). Abaixo, medidas de objetos conhecidos como referência de tamanho.
    Private Sub DesenharRegua()
        Dim cor = Paleta.ComAlfa(Brushes.White, 200)
        Dim x0 = 40 + Diametro / 2
        Dim xMax = _largura - 40 - Diametro / 2
        Const yBase As Double = 88

        Dim mm = 0
        Do
            Dim x = x0 + mm * PxPorMm
            If x > xMax Then Exit Do
            Dim alt = If(mm Mod 100 = 0, 16, If(mm Mod 50 = 0, 11, 6))
            AdicionarLinha(x, yBase, x, yBase + alt, cor, If(mm Mod 100 = 0, 1.5, 1))
            If mm Mod 100 = 0 Then
                Dim t = Texto(If(mm = 0, "0", $"{mm \ 10} cm"), 11, cor)
                Canvas.SetLeft(t, x + 3)
                Canvas.SetTop(t, yBase + 14)
                _tela.Children.Add(t)
            End If
            mm += 10
        Loop

        ' Objetos de referência, cada um em uma linha, medidos a partir do zero da régua
        Dim referencias = {Tuple.Create("Cartão de crédito  85,6 mm", 85.6), Tuple.Create("Folha A4 (lado maior)  297 mm", 297.0),
                           Tuple.Create("1 metro", 1000.0)}
        Dim y = yBase + 48
        For Each r In referencias
            Dim x2 = x0 + r.Item2 * PxPorMm
            If x2 > xMax Then Continue For
            Dim azul = Paleta.Azul
            AdicionarLinha(x0, y, x2, y, azul, 2)
            AdicionarLinha(x0, y - 5, x0, y + 5, azul, 2)
            AdicionarLinha(x2, y - 5, x2, y + 5, azul, 2)
            Dim t = Texto(r.Item1, 11, cor)
            Canvas.SetLeft(t, x2 + 8)
            Canvas.SetTop(t, y - 9)
            _tela.Children.Add(t)
            y += 20
        Next
    End Sub

    Private Sub AdicionarLinha(x1 As Double, y1 As Double, x2 As Double, y2 As Double, cor As Brush, espessura As Double)
        _tela.Children.Add(New Line() With {.X1 = x1, .Y1 = y1, .X2 = x2, .Y2 = y2, .Stroke = cor, .StrokeThickness = espessura})
    End Sub

    Private Shared Function Texto(conteudo As String, tamanho As Double, cor As Brush) As TextBlock
        Return New TextBlock() With {.Text = conteudo, .FontSize = tamanho, .Foreground = cor}
    End Function

    Private Sub AtualizarRotulo()
        _rotulo.Text = If(_velocidadeMmS > 0, $"Velocidade linear: {_velocidadeMmS:F1} mm/s", "Preencha passo e velocidade")
    End Sub
End Class
