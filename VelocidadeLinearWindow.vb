Imports System.IO
Imports System.Windows.Media
Imports System.Windows.Media.Effects
Imports System.Windows.Shapes

' Cartão flutuante na largura do monitor com uma bolinha que percorre a tela na velocidade linear (mm/s)
' calculada na cronoanálise, para dar noção do movimento. A escala usa 96 DPI nominais (1 mm = 96/25,4 px),
' então é uma aproximação do tamanho físico: o Windows não informa a medida real do monitor.
Friend Class VelocidadeLinearWindow
    Inherits Window

    Private Const PxPorMmNominal As Double = 96.0 / 25.4
    Private Const Diametro As Double = 26
    Private Const Margem As Double = 16          ' respiro ao redor do cartão (para a sombra)
    Private Const Recuo As Double = 36           ' margem interna do cartão
    Private Const YTrilho As Double = 92

    Private ReadOnly _tela As Canvas
    Private ReadOnly _bola As Ellipse
    Private ReadOnly _rastro As Border
    Private ReadOnly _valor As Run
    Private ReadOnly _secundario As TextBlock
    Private ReadOnly _cronometro As New Stopwatch()
    Private _velocidadeMmS As Double
    Private _posicaoBase As Double      ' posição (px) no instante em que a velocidade foi trocada
    Private _largura As Double          ' largura útil do cartão
    Private ReadOnly _regua As New Canvas()
    Private ReadOnly _dica As TextBlock
    Private _pxPorMm As Double = EscalaSalva()
    Private _redesenharRegua As Action

    ' Escala calibrada pelo usuário (px por mm), guardada entre sessões; sem calibração vale o nominal de 96 DPI
    Private Shared ReadOnly ArquivoEscala As String = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EditorDeVideos", "escala_regua.txt")

    Private Shared Function EscalaSalva() As Double
        Try
            Dim v As Double
            If File.Exists(ArquivoEscala) AndAlso Double.TryParse(File.ReadAllText(ArquivoEscala).Trim(),
                    Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, v) AndAlso
                    v > PxPorMmNominal * 0.3 AndAlso v < PxPorMmNominal * 3 Then Return v
        Catch
        End Try
        Return PxPorMmNominal
    End Function

    Private Sub SalvarEscala()
        Try
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ArquivoEscala))
            If Math.Abs(_pxPorMm - PxPorMmNominal) < 0.0001 Then
                If File.Exists(ArquivoEscala) Then File.Delete(ArquivoEscala)
            Else
                File.WriteAllText(ArquivoEscala, _pxPorMm.ToString("R", Globalization.CultureInfo.InvariantCulture))
            End If
        Catch
        End Try
    End Sub

    ' Ajusta a escala (fator multiplicativo; 0 restaura o nominal) e redesenha a régua
    Private Sub AjustarEscala(fator As Double)
        _pxPorMm = If(fator = 0, PxPorMmNominal, Math.Max(PxPorMmNominal * 0.3, Math.Min(PxPorMmNominal * 3, _pxPorMm * fator)))
        _redesenharRegua?.Invoke()
        AtualizarTextos()
    End Sub

    Public Sub New()
        _largura = SystemParameters.PrimaryScreenWidth - Margem * 2
        WindowStyle = WindowStyle.None
        ResizeMode = ResizeMode.NoResize
        ShowInTaskbar = False
        Topmost = True
        AllowsTransparency = True
        Background = Brushes.Transparent
        Width = SystemParameters.PrimaryScreenWidth
        Height = 270
        Left = 0
        Top = SystemParameters.PrimaryScreenHeight - Height - 40

        Dim acento = Paleta.Azul.Color
        Dim suave = Paleta.Pincel(Color.FromArgb(150, 255, 255, 255))
        Dim claro = Paleta.Pincel(Color.FromArgb(235, 255, 255, 255))

        _tela = New Canvas() With {.Width = _largura, .Height = Height - Margem * 2}

        ' Cartão escuro com leve degradê, borda sutil e sombra
        Dim fundo As New LinearGradientBrush(Color.FromRgb(&H20, &H25, &H33), Color.FromRgb(&H11, &H14, &H1C), 90)
        Dim cartao As New Border() With {
            .Margin = New Thickness(Margem), .CornerRadius = New CornerRadius(18), .Background = fundo,
            .BorderBrush = Paleta.Pincel(Color.FromArgb(40, 255, 255, 255)), .BorderThickness = New Thickness(1),
            .Effect = New DropShadowEffect() With {.BlurRadius = 28, .ShadowDepth = 4, .Opacity = 0.5, .Color = Colors.Black},
            .Child = _tela}

        ' Cabeçalho: legenda, valor em destaque e equivalências
        Dim legenda = Texto("VELOCIDADE LINEAR", 11, suave)
        legenda.FontWeight = FontWeights.SemiBold
        Canvas.SetLeft(legenda, Recuo)
        Canvas.SetTop(legenda, 16)
        _tela.Children.Add(legenda)

        _valor = New Run() With {.FontSize = 30, .FontWeight = FontWeights.SemiBold}
        Dim linhaValor As New TextBlock() With {.Foreground = Brushes.White}
        linhaValor.Inlines.Add(_valor)
        linhaValor.Inlines.Add(New Run(" mm/s") With {.FontSize = 14, .Foreground = suave})
        Canvas.SetLeft(linhaValor, Recuo)
        Canvas.SetTop(linhaValor, 30)
        _tela.Children.Add(linhaValor)

        _secundario = Texto("", 12.5, suave)
        Canvas.SetLeft(_secundario, Recuo + 190)
        Canvas.SetTop(_secundario, 47)
        _tela.Children.Add(_secundario)

        _dica = Texto("", 11.5, suave)
        _dica.TextAlignment = TextAlignment.Right
        Canvas.SetRight(_dica, Recuo)
        Canvas.SetTop(_dica, 16)
        _tela.Children.Add(_dica)

        ' Trilho com rastro em degradê atrás da bolinha
        Dim x0 = Recuo + Diametro / 2
        Dim larguraTrilho = _largura - Recuo * 2
        Dim trilho As New Border() With {.Height = 8, .Width = larguraTrilho, .CornerRadius = New CornerRadius(4),
                                         .Background = Paleta.Pincel(Color.FromArgb(38, 255, 255, 255))}
        Canvas.SetLeft(trilho, Recuo)
        Canvas.SetTop(trilho, YTrilho - 4)
        _tela.Children.Add(trilho)

        _rastro = New Border() With {.Height = 8, .Width = Diametro / 2, .CornerRadius = New CornerRadius(4),
                                     .Background = New LinearGradientBrush(Color.FromArgb(0, acento.R, acento.G, acento.B), acento, 0)}
        Canvas.SetLeft(_rastro, Recuo)
        Canvas.SetTop(_rastro, YTrilho - 4)
        _tela.Children.Add(_rastro)

        ' Bolinha com brilho
        Dim miolo As New RadialGradientBrush(Colors.White, acento) With {.GradientOrigin = New Point(0.35, 0.3)}
        _bola = New Ellipse() With {.Width = Diametro, .Height = Diametro, .Fill = miolo,
                                    .Stroke = Paleta.Pincel(Color.FromArgb(230, 255, 255, 255)), .StrokeThickness = 2,
                                    .Effect = New DropShadowEffect() With {.Color = acento, .BlurRadius = 22, .ShadowDepth = 0, .Opacity = 0.9}}
        Canvas.SetTop(_bola, YTrilho - Diametro / 2)
        Canvas.SetLeft(_bola, Recuo)
        _tela.Children.Add(_bola)

        _tela.Children.Add(_regua)
        _redesenharRegua = Sub()
                               _regua.Children.Clear()
                               DesenharRegua(x0, _largura - Recuo - Diametro / 2, suave, claro, acento)
                           End Sub
        _redesenharRegua()

        Content = cartao
        AtualizarTextos()
        AddHandler MouseLeftButtonDown, Sub() Close()
        AddHandler KeyDown, Sub(s, e)
                                Dim passo = If(Keyboard.Modifiers = ModifierKeys.Shift, 0.05, 0.005)
                                Select Case e.Key
                                    Case Key.Escape : Close()
                                    Case Key.Right, Key.Up : AjustarEscala(1 + passo)
                                    Case Key.Left, Key.Down : AjustarEscala(1 / (1 + passo))
                                    Case Key.R : AjustarEscala(0)
                                End Select
                            End Sub
        AddHandler MouseWheel, Sub(s, e) AjustarEscala(If(e.Delta > 0, 1.005, 1 / 1.005))
        AddHandler Loaded, Sub()
                               _cronometro.Restart()
                               AddHandler CompositionTarget.Rendering, AddressOf Quadro
                           End Sub
        AddHandler Closed, Sub()
                               RemoveHandler CompositionTarget.Rendering, AddressOf Quadro
                               SalvarEscala()
                           End Sub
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
            AtualizarTextos()
        End Set
    End Property

    Private ReadOnly Property Percurso As Double
        Get
            Return Math.Max(1, _largura - Recuo * 2 - Diametro)
        End Get
    End Property

    ' Posição (px) ao longo do percurso; ao chegar ao fim volta ao começo
    Private Function Posicao() As Double
        Dim p = _posicaoBase + _velocidadeMmS * _pxPorMm * _cronometro.Elapsed.TotalSeconds
        Return p Mod Percurso
    End Function

    Private Sub Quadro(sender As Object, e As EventArgs)
        Dim p = Posicao()
        Canvas.SetLeft(_bola, Recuo + p)
        _rastro.Width = p + Diametro / 2
    End Sub

    ' Régua sob a barra: o zero fica no centro da bolinha na largada; risco a cada 10 mm, médio a cada 50 mm
    ' e número a cada 100 mm (em cm). Abaixo, objetos conhecidos como referência de tamanho.
    Private Sub DesenharRegua(x0 As Double, xMax As Double, suave As Brush, claro As Brush, acento As Color)
        Dim traco = Paleta.Pincel(Color.FromArgb(120, 255, 255, 255))
        Const yBase As Double = 116

        Dim mm = 0
        Do
            Dim x = x0 + mm * _pxPorMm
            If x > xMax Then Exit Do
            Dim maior = mm Mod 100 = 0
            Dim alt = If(maior, 15, If(mm Mod 50 = 0, 10, 5))
            AdicionarLinha(x, yBase, x, yBase + alt, If(maior, claro, traco), If(maior, 1.5, 1))
            If maior Then
                Dim t = Texto(If(mm = 0, "0", $"{mm \ 10} cm"), 11, suave)
                Canvas.SetLeft(t, x + 4)
                Canvas.SetTop(t, yBase + 12)
                _regua.Children.Add(t)
            End If
            mm += 10
        Loop

        ' Objetos de referência, um por linha, medidos a partir do zero da régua
        Dim referencias = {Tuple.Create("Cartão de crédito · 85,6 mm", 85.6), Tuple.Create("Folha A4, lado maior · 297 mm", 297.0),
                           Tuple.Create("1 metro", 1000.0)}
        Dim corRef = Paleta.Pincel(Color.FromArgb(255, acento.R, acento.G, acento.B))
        Dim y = yBase + 52
        For Each r In referencias
            Dim x2 = x0 + r.Item2 * _pxPorMm
            If x2 > xMax Then Continue For
            AdicionarLinha(x0, y, x2, y, corRef, 2.5)
            AdicionarLinha(x0, y - 5, x0, y + 5, corRef, 2.5)
            AdicionarLinha(x2, y - 5, x2, y + 5, corRef, 2.5)
            Dim t = Texto(r.Item1, 11.5, claro)
            Canvas.SetLeft(t, x2 + 10)
            Canvas.SetTop(t, y - 9)
            _regua.Children.Add(t)
            y += 22
        Next
    End Sub

    Private Sub AdicionarLinha(x1 As Double, y1 As Double, x2 As Double, y2 As Double, cor As Brush, espessura As Double)
        _regua.Children.Add(New Line() With {.X1 = x1, .Y1 = y1, .X2 = x2, .Y2 = y2, .Stroke = cor, .StrokeThickness = espessura,
                                            .StrokeStartLineCap = PenLineCap.Round, .StrokeEndLineCap = PenLineCap.Round})
    End Sub

    Private Shared Function Texto(conteudo As String, tamanho As Double, cor As Brush) As TextBlock
        Return New TextBlock() With {.Text = conteudo, .FontSize = tamanho, .Foreground = cor}
    End Function

    Private Sub AtualizarTextos()
        _dica.Text = $"Calibre a escala com uma folha A4 de verdade: ← → (Shift = ajuste maior) ou roda do mouse" & vbLf &
                     $"Escala atual: {_pxPorMm / PxPorMmNominal:P1} do nominal  ·  R restaura  ·  Esc ou clique fecha"
        If _velocidadeMmS > 0 Then
            _valor.Text = _velocidadeMmS.ToString("F1")
            _secundario.Text = $"{_velocidadeMmS / 10:F2} cm/s  ·  {_velocidadeMmS * 0.06:F2} m/min"
        Else
            _valor.Text = "—"
            _secundario.Text = "Preencha passo e velocidade"
        End If
    End Sub
End Class
