Imports System.IO
Imports System.Windows.Media
Imports System.Windows.Media.Effects
Imports System.Windows.Shapes

' Cartão flutuante na largura do monitor com uma bolinha que percorre a tela na velocidade linear (mm/s)
' calculada na cronoanálise, para dar noção do movimento. A primeira pista usa a velocidade da cronoanálise;
' o botão "+" acrescenta pistas na mesma escala com outra velocidade para comparar. Um cronômetro mostra o
' tempo passando. A escala parte de 96 DPI nominais (1 mm = 96/25,4 px) e pode ser calibrada com uma folha A4.
Friend Class VelocidadeLinearWindow
    Inherits Window

    Private Const PxPorMmNominal As Double = 96.0 / 25.4
    Private Const Diametro As Double = 26
    Private Const Margem As Double = 16          ' respiro ao redor do cartão (para a sombra)
    Private Const Recuo As Double = 36           ' margem interna do cartão
    Private Const YPrincipal As Double = 70      ' topo da primeira pista (abaixo do cabeçalho)
    Private Const YExtras As Double = 118        ' topo da primeira pista adicional (abaixo da principal)
    Private Const AlturaExtra As Double = 64
    Private Const MaxExtras As Integer = 4

    ' Uma pista: trilho, rastro, bolinha e régua, com a própria velocidade
    Private Class Pista
        Public Velocidade As Double      ' mm/s = passo * ciclos por hora / 3600
        Public Passo As Double           ' mm
        Public Ciclos As Double          ' ciclos (itens) por hora
        Public BaseMm As Double          ' posição (mm) no instante T0
        Public T0 As Double
        Public Cor As Color
        Public YTrilho As Double
        Public Bola As Ellipse
        Public Rastro As Border
    End Class

    Private ReadOnly _pistas As New List(Of Pista)()
    Private ReadOnly _tela As Canvas
    Private ReadOnly _corpo As New Canvas()
    Private ReadOnly _refs As New Canvas()
    Private ReadOnly _regua As New Canvas()
    Private _yRegua As Double
    Private ReadOnly _valor As Run
    Private ReadOnly _secundario As TextBlock
    Private ReadOnly _dica As TextBlock
    Private ReadOnly _segundos As Run
    Private ReadOnly _centesimos As Run
    Private ReadOnly _btnMais As Border
    Private ReadOnly _btnPlay As Border
    Private _rodando As Boolean
    Private _acumulado As Double         ' segundos já decorridos até a última pausa
    Private _inicio As Long              ' timestamp de quando voltou a rodar
    Private _tAnterior As Double
    Private _limite As Double            ' segundos em que o movimento para; 0 = sem limite
    Private ReadOnly _suave As Brush = Paleta.Pincel(Color.FromArgb(150, 255, 255, 255))
    Private ReadOnly _claro As Brush = Paleta.Pincel(Color.FromArgb(235, 255, 255, 255))
    Private _largura As Double          ' largura útil do cartão
    Private _pxPorMm As Double = EscalaSalva()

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

    Public Sub New()
        _largura = SystemParameters.PrimaryScreenWidth - Margem * 2
        WindowStyle = WindowStyle.None
        ResizeMode = ResizeMode.NoResize
        ShowInTaskbar = False
        Topmost = True
        AllowsTransparency = True
        Background = Brushes.Transparent
        Width = SystemParameters.PrimaryScreenWidth
        Left = 0

        _tela = New Canvas() With {.Width = _largura}

        ' Cartão escuro com leve degradê, borda sutil e sombra
        Dim fundo As New LinearGradientBrush(Color.FromRgb(&H20, &H25, &H33), Color.FromRgb(&H11, &H14, &H1C), 90)
        Dim cartao As New Border() With {
            .Margin = New Thickness(Margem), .CornerRadius = New CornerRadius(18), .Background = fundo,
            .BorderBrush = Paleta.Pincel(Color.FromArgb(40, 255, 255, 255)), .BorderThickness = New Thickness(1),
            .Effect = New DropShadowEffect() With {.BlurRadius = 28, .ShadowDepth = 4, .Opacity = 0.5, .Color = Colors.Black},
            .Child = _tela}

        ' Cabeçalho: legenda, valor em destaque e equivalências
        Dim legenda = Texto("VELOCIDADE LINEAR", 11, _suave)
        legenda.FontWeight = FontWeights.SemiBold
        Canvas.SetLeft(legenda, Recuo)
        Canvas.SetTop(legenda, 16)
        _tela.Children.Add(legenda)

        _valor = New Run() With {.FontSize = 30, .FontWeight = FontWeights.SemiBold}
        Dim linhaValor As New TextBlock() With {.Foreground = Brushes.White}
        linhaValor.Inlines.Add(_valor)
        linhaValor.Inlines.Add(New Run(" mm/s") With {.FontSize = 14, .Foreground = _suave})
        Canvas.SetLeft(linhaValor, Recuo)
        Canvas.SetTop(linhaValor, 30)
        _tela.Children.Add(linhaValor)

        _secundario = Texto("", 12.5, _suave)
        Canvas.SetLeft(_secundario, Recuo + 190)
        Canvas.SetTop(_secundario, 47)
        _tela.Children.Add(_secundario)

        ' Cronômetro: segundos grandes e centésimos menores
        Dim xRelogio = _largura / 2 - 150
        Dim legendaTempo = Texto("TEMPO", 11, _suave)
        legendaTempo.FontWeight = FontWeights.SemiBold
        Canvas.SetLeft(legendaTempo, xRelogio)
        Canvas.SetTop(legendaTempo, 16)
        _tela.Children.Add(legendaTempo)

        _segundos = New Run("0") With {.FontSize = 30, .FontWeight = FontWeights.SemiBold}
        _centesimos = New Run(".00") With {.FontSize = 17, .Foreground = _suave}
        Dim relogio As New TextBlock() With {.Foreground = Brushes.White}
        relogio.Inlines.Add(_segundos)
        relogio.Inlines.Add(_centesimos)
        relogio.Inlines.Add(New Run(" s") With {.FontSize = 14, .Foreground = _suave})
        Canvas.SetLeft(relogio, xRelogio)
        Canvas.SetTop(relogio, 30)
        _tela.Children.Add(relogio)

        ' Play/pause à esquerda do cronômetro
        _btnPlay = CriarBotao(&HE769, "Pausar / continuar (Espaço)", Paleta.Azul, AddressOf AlternarPlay, 38)
        Canvas.SetLeft(_btnPlay, xRelogio - 50)
        Canvas.SetTop(_btnPlay, 26)
        _tela.Children.Add(_btnPlay)

        ' Limite de tempo: o movimento para ao chegar nele (vazio ou 0 = sem limite)
        Dim legendaLimite = Texto("PARAR EM", 11, _suave)
        legendaLimite.FontWeight = FontWeights.SemiBold
        Canvas.SetLeft(legendaLimite, xRelogio + 150)
        Canvas.SetTop(legendaLimite, 16)
        _tela.Children.Add(legendaLimite)

        Dim caixaLimite As New TextBox() With {
            .Width = 84, .Height = 28, .Foreground = Brushes.White, .CaretBrush = Brushes.White,
            .Background = Paleta.Pincel(Color.FromArgb(40, 255, 255, 255)), .BorderBrush = Paleta.Pincel(Color.FromArgb(90, 255, 255, 255)),
            .VerticalContentAlignment = VerticalAlignment.Center, .Padding = New Thickness(6, 0, 6, 0), .FontSize = 14,
            .ToolTip = "Tempo em segundos em que o movimento para (ex.: 5,00). Vazio = sem limite"}
        Canvas.SetLeft(caixaLimite, xRelogio + 150)
        Canvas.SetTop(caixaLimite, 34)
        AddHandler caixaLimite.TextChanged, Sub()
                                                Dim v As Double
                                                If Double.TryParse(caixaLimite.Text.Trim().Replace(",", "."), Globalization.NumberStyles.Float,
                                                                   Globalization.CultureInfo.InvariantCulture, v) AndAlso v > 0 Then
                                                    _limite = v
                                                Else
                                                    _limite = 0
                                                End If
                                            End Sub
        _tela.Children.Add(caixaLimite)
        Dim unidadeLimite = Texto("s", 13, _suave)
        Canvas.SetLeft(unidadeLimite, xRelogio + 242)
        Canvas.SetTop(unidadeLimite, 38)
        _tela.Children.Add(unidadeLimite)

        ' Botões no canto: fechar, adicionar pista e reiniciar
        Dim btnFechar = CriarBotao(&HE711, "Fechar (Esc)", Paleta.Vermelho, AddressOf Close)
        Canvas.SetRight(btnFechar, 16)
        Canvas.SetTop(btnFechar, 14)
        _tela.Children.Add(btnFechar)

        _btnMais = CriarBotao(&HE710, "Adicionar outra pista na mesma escala com outra velocidade", Paleta.Azul, AddressOf AdicionarPista)
        Canvas.SetRight(_btnMais, 56)
        Canvas.SetTop(_btnMais, 14)
        _tela.Children.Add(_btnMais)

        Dim btnReiniciar = CriarBotao(&HE72C, "Reiniciar do zero (cronômetro e bolinhas)", Paleta.Azul, AddressOf Reiniciar)
        Canvas.SetRight(btnReiniciar, 96)
        Canvas.SetTop(btnReiniciar, 14)
        _tela.Children.Add(btnReiniciar)

        _dica = Texto("", 11.5, _suave)
        _dica.TextAlignment = TextAlignment.Right
        Canvas.SetRight(_dica, 146)
        Canvas.SetTop(_dica, 16)
        _tela.Children.Add(_dica)

        _tela.Children.Add(_corpo)

        _pistas.Add(New Pista() With {.Cor = Paleta.Azul.Color})
        Reconstruir()
        AtualizarTextos()

        Content = cartao
        AddHandler KeyDown, Sub(s, e)
                                If e.Key = Key.Escape Then
                                    Close()
                                ElseIf Not TypeOf e.OriginalSource Is TextBox Then
                                    Dim passo = If(Keyboard.Modifiers = ModifierKeys.Shift, 0.05, 0.005)
                                    Select Case e.Key
                                        Case Key.Space : AlternarPlay()
                                        Case Key.Right, Key.Up : AjustarEscala(1 + passo)
                                        Case Key.Left, Key.Down : AjustarEscala(1 / (1 + passo))
                                        Case Key.R : AjustarEscala(0)
                                    End Select
                                End If
                            End Sub
        AddHandler MouseWheel, Sub(s, e) AjustarEscala(If(e.Delta > 0, 1.005, 1 / 1.005))
        AddHandler Loaded, Sub()
                               Tocar()
                               AddHandler CompositionTarget.Rendering, AddressOf Quadro
                           End Sub
        AddHandler Closed, Sub()
                               RemoveHandler CompositionTarget.Rendering, AddressOf Quadro
                               SalvarEscala()
                           End Sub
    End Sub

    ' Passo (mm) e ciclos por hora da primeira pista, vindos da cronoanálise; podem ser trocados com a janela
    ' aberta (a bolinha mantém a posição)
    Public Sub Definir(passoMm As Double, ciclosPorHora As Double)
        Dim p = _pistas(0)
        Rebase(p)
        p.Passo = passoMm
        p.Ciclos = ciclosPorHora
        p.Velocidade = passoMm * ciclosPorHora / 3600.0
        AtualizarTextos()
    End Sub

    ' --- Tempo e posição ---

    Private Function Agora() As Double
        Return If(_rodando, _acumulado + (Stopwatch.GetTimestamp() - _inicio) / Stopwatch.Frequency, _acumulado)
    End Function

    Private Sub Tocar()
        ' Parado no limite: tocar de novo recomeça do zero (se o limite foi aumentado, continua de onde parou)
        If _limite > 0 AndAlso _acumulado >= _limite Then ZerarMovimento()
        _inicio = Stopwatch.GetTimestamp()
        _rodando = True
        AtualizarIconePlay()
    End Sub

    Private Sub Pausar()
        If Not _rodando Then Return
        _acumulado = Agora()
        _rodando = False
        AtualizarIconePlay()
    End Sub

    Private Sub AlternarPlay()
        If _rodando Then Pausar() Else Tocar()
    End Sub

    Private Sub AtualizarIconePlay()
        CType(_btnPlay.Child, TextBlock).Text = ChrW(If(_rodando, &HE769, &HE768)).ToString()
    End Sub

    Private Sub ZerarMovimento()
        _acumulado = 0
        _tAnterior = 0
        For Each p In _pistas
            p.BaseMm = 0
            p.T0 = 0
        Next
    End Sub

    Private ReadOnly Property PercursoPx As Double
        Get
            Return Math.Max(1, _largura - Recuo * 2 - Diametro)
        End Get
    End Property

    ' Posição (mm) ao longo do percurso; ao chegar ao fim volta ao começo
    Private Function PosicaoMm(p As Pista, t As Double) As Double
        Return (p.BaseMm + p.Velocidade * (t - p.T0)) Mod (PercursoPx / _pxPorMm)
    End Function

    ' Fixa a posição atual como ponto de partida, para trocar velocidade ou escala sem a bolinha pular
    Private Sub Rebase(p As Pista)
        Dim t = Agora()
        p.BaseMm = PosicaoMm(p, t)
        p.T0 = t
    End Sub

    Private Sub Quadro(sender As Object, e As EventArgs)
        Dim t = Agora()
        If _rodando AndAlso _limite > 0 AndAlso t >= _limite Then
            ' Chegou ao tempo travado: para exatamente nele (se o limite foi baixado para antes do tempo atual, só pausa)
            If _tAnterior < _limite Then t = _limite
            _acumulado = t
            _rodando = False
            AtualizarIconePlay()
        End If
        _tAnterior = t
        For Each p In _pistas
            Dim px = PosicaoMm(p, t) * _pxPorMm
            Canvas.SetLeft(p.Bola, Recuo + px)
            p.Rastro.Width = px + Diametro / 2
        Next
        Dim cs = CLng(Math.Floor(t * 100))
        _segundos.Text = (cs \ 100).ToString()
        _centesimos.Text = "." & (cs Mod 100).ToString("00")
    End Sub

    Private Sub Reiniciar()
        ZerarMovimento()
        _rodando = False
        Tocar()
    End Sub

    ' --- Pistas ---

    Private Sub AdicionarPista()
        If _pistas.Count - 1 >= MaxExtras Then Return
        Dim cores = {Paleta.Laranja.Color, Paleta.Verde.Color, Paleta.Vermelho.Color, Color.FromRgb(&HAB, &H47, &HBC)}
        ' Começa com o mesmo passo e a metade dos ciclos por hora, para já mostrar a diferença
        Dim princ = _pistas(0)
        Dim passo = If(princ.Passo > 0, princ.Passo, 10)
        Dim ciclos = If(princ.Ciclos > 0, Math.Round(princ.Ciclos / 2, 1), 1000)
        Dim p As New Pista() With {.Passo = passo, .Ciclos = ciclos, .Velocidade = passo * ciclos / 3600.0,
                                   .Cor = cores((_pistas.Count - 1) Mod cores.Length), .T0 = Agora()}
        _pistas.Add(p)
        Reconstruir()
    End Sub

    Private Sub RemoverPista(p As Pista)
        _pistas.Remove(p)
        Reconstruir()
    End Sub

    ' Recria os elementos de todas as pistas (ao adicionar ou remover) e ajusta a altura da janela
    Private Sub Reconstruir()
        _corpo.Children.Clear()
        _refs.Children.Clear()
        _corpo.Children.Add(_refs)

        For i = 0 To _pistas.Count - 1
            Dim p = _pistas(i)
            Dim yb = If(i = 0, YPrincipal, YExtras + (i - 1) * AlturaExtra)
            p.YTrilho = If(i = 0, yb + 22, yb + 46)

            If i > 0 Then AdicionarControlesPista(p, yb)

            Dim trilho As New Border() With {.Height = 8, .Width = _largura - Recuo * 2, .CornerRadius = New CornerRadius(4),
                                             .Background = Paleta.Pincel(Color.FromArgb(38, 255, 255, 255))}
            Canvas.SetLeft(trilho, Recuo)
            Canvas.SetTop(trilho, p.YTrilho - 4)
            _corpo.Children.Add(trilho)

            p.Rastro = New Border() With {.Height = 8, .Width = Diametro / 2, .CornerRadius = New CornerRadius(4),
                                          .Background = New LinearGradientBrush(Color.FromArgb(0, p.Cor.R, p.Cor.G, p.Cor.B), p.Cor, 0)}
            Canvas.SetLeft(p.Rastro, Recuo)
            Canvas.SetTop(p.Rastro, p.YTrilho - 4)
            _corpo.Children.Add(p.Rastro)

            Dim miolo As New RadialGradientBrush(Colors.White, p.Cor) With {.GradientOrigin = New Point(0.35, 0.3)}
            p.Bola = New Ellipse() With {.Width = Diametro, .Height = Diametro, .Fill = miolo,
                                         .Stroke = Paleta.Pincel(Color.FromArgb(230, 255, 255, 255)), .StrokeThickness = 2,
                                         .Effect = New DropShadowEffect() With {.Color = p.Cor, .BlurRadius = 22, .ShadowDepth = 0, .Opacity = 0.9}}
            Canvas.SetTop(p.Bola, p.YTrilho - Diametro / 2)
            Canvas.SetLeft(p.Bola, Recuo)
            _corpo.Children.Add(p.Bola)

        Next

        _corpo.Children.Add(_regua)
        _yRegua = _pistas(_pistas.Count - 1).YTrilho + 24
        DesenharReguas()

        Dim altura = _yRegua + 124
        _tela.Height = altura
        Height = altura + Margem * 2
        Top = Math.Max(0, SystemParameters.PrimaryScreenHeight - Height - 40)
        _btnMais.Opacity = If(_pistas.Count - 1 >= MaxExtras, 0.35, 1)
    End Sub

    ' Linha de controles de uma pista adicional: cor, velocidade editável e remover
    Private Sub AdicionarControlesPista(p As Pista, yb As Double)
        Dim ponto As New Ellipse() With {.Width = 10, .Height = 10, .Fill = Paleta.Pincel(p.Cor)}
        Canvas.SetLeft(ponto, Recuo + 2)
        Canvas.SetTop(ponto, yb + 9)
        _corpo.Children.Add(ponto)

        Dim resultado = Texto("", 13, _claro)
        resultado.FontWeight = FontWeights.SemiBold
        Dim atualizarResultado = Sub() resultado.Text = $"= {p.Velocidade:F1} mm/s"
        atualizarResultado()

        ' Passo (mm) e ciclos por hora, como na cronoanálise; a velocidade da pista é calculada deles
        Dim campo = Function(x As Double, valor As Double, dica As String, aplicar As Action(Of Double)) As TextBox
                        Dim caixa As New TextBox() With {
                            .Width = 78, .Height = 26, .Text = valor.ToString("0.##"), .Foreground = Brushes.White, .CaretBrush = Brushes.White,
                            .Background = Paleta.Pincel(Color.FromArgb(40, 255, 255, 255)), .BorderBrush = Paleta.Pincel(Color.FromArgb(90, 255, 255, 255)),
                            .VerticalContentAlignment = VerticalAlignment.Center, .Padding = New Thickness(6, 0, 6, 0), .ToolTip = dica}
                        Canvas.SetLeft(caixa, x)
                        Canvas.SetTop(caixa, yb + 1)
                        AddHandler caixa.TextChanged, Sub()
                                                          Dim v As Double
                                                          If Double.TryParse(caixa.Text.Trim().Replace(",", "."), Globalization.NumberStyles.Float,
                                                                             Globalization.CultureInfo.InvariantCulture, v) AndAlso v >= 0 Then
                                                              Rebase(p)
                                                              aplicar(v)
                                                              p.Velocidade = p.Passo * p.Ciclos / 3600.0
                                                              atualizarResultado()
                                                          End If
                                                      End Sub
                        _corpo.Children.Add(caixa)
                        Return caixa
                    End Function

        Dim rotuloPasso = Texto("Passo (mm)", 12, _suave)
        Canvas.SetLeft(rotuloPasso, Recuo + 20)
        Canvas.SetTop(rotuloPasso, yb + 6)
        _corpo.Children.Add(rotuloPasso)
        campo(Recuo + 90, p.Passo, "Passo em milímetros desta pista", Sub(v) p.Passo = v)

        Dim rotuloCiclos = Texto("Itens/h", 12, _suave)
        Canvas.SetLeft(rotuloCiclos, Recuo + 184)
        Canvas.SetTop(rotuloCiclos, yb + 6)
        _corpo.Children.Add(rotuloCiclos)
        campo(Recuo + 236, p.Ciclos, "Velocidade desta pista em ciclos (itens) por hora", Sub(v) p.Ciclos = v)

        Canvas.SetLeft(resultado, Recuo + 328)
        Canvas.SetTop(resultado, yb + 5)
        _corpo.Children.Add(resultado)

        Dim remover = CriarBotao(&HE711, "Remover esta pista", Paleta.Vermelho, Sub() RemoverPista(p), 26)
        Canvas.SetLeft(remover, Recuo + 460)
        Canvas.SetTop(remover, yb + 1)
        _corpo.Children.Add(remover)
    End Sub

    ' --- Escala e régua ---

    ' Ajusta a escala (fator multiplicativo; 0 restaura o nominal) e redesenha as réguas
    Private Sub AjustarEscala(fator As Double)
        For Each p In _pistas
            Rebase(p)    ' mantém a posição em mm, então a bolinha acompanha a nova escala sem pular
        Next
        _pxPorMm = If(fator = 0, PxPorMmNominal, Math.Max(PxPorMmNominal * 0.3, Math.Min(PxPorMmNominal * 3, _pxPorMm * fator)))
        DesenharReguas()
        AtualizarTextos()
    End Sub

    Private Sub DesenharReguas()
        _regua.Children.Clear()
        DesenharRegua()
        _refs.Children.Clear()
        DesenharReferencias(_yRegua)
    End Sub

    ' Régua única, sob a última pista, valendo para todas: o zero fica no centro da bolinha na largada; risco a cada 10 mm, médio a cada 50 mm
    ' e número a cada 100 mm (em cm)
    Private Sub DesenharRegua()
        Dim traco = Paleta.Pincel(Color.FromArgb(120, 255, 255, 255))
        Dim yBase = _yRegua
        Dim x0 = Recuo + Diametro / 2
        Dim xMax = _largura - Recuo - Diametro / 2

        Dim mm = 0
        Do
            Dim x = x0 + mm * _pxPorMm
            If x > xMax Then Exit Do
            Dim maior = mm Mod 100 = 0
            Dim alt = If(maior, 15, If(mm Mod 50 = 0, 10, 5))
            AdicionarLinha(_regua, x, yBase, x, yBase + alt, If(maior, _claro, traco), If(maior, 1.5, 1))
            If maior Then
                Dim t = Texto(If(mm = 0, "0", $"{mm \ 10} cm"), 11, _suave)
                Canvas.SetLeft(t, x + 4)
                Canvas.SetTop(t, yBase + 12)
                _regua.Children.Add(t)
            End If
            mm += 10
        Loop
    End Sub

    ' Objetos conhecidos como referência de tamanho, um por linha, medidos a partir do zero da régua
    Private Sub DesenharReferencias(yBase As Double)
        Dim x0 = Recuo + Diametro / 2
        Dim xMax = _largura - Recuo - Diametro / 2
        Dim referencias = {Tuple.Create("Cartão de crédito · 85,6 mm", 85.6), Tuple.Create("Folha A4, lado maior · 297 mm", 297.0),
                           Tuple.Create("1 metro", 1000.0)}
        Dim corRef = Paleta.Pincel(Paleta.Azul.Color)
        Dim y = yBase + 52
        For Each r In referencias
            Dim x2 = x0 + r.Item2 * _pxPorMm
            If x2 > xMax Then Continue For
            AdicionarLinha(_refs, x0, y, x2, y, corRef, 2.5)
            AdicionarLinha(_refs, x0, y - 5, x0, y + 5, corRef, 2.5)
            AdicionarLinha(_refs, x2, y - 5, x2, y + 5, corRef, 2.5)
            Dim t = Texto(r.Item1, 11.5, _claro)
            Canvas.SetLeft(t, x2 + 10)
            Canvas.SetTop(t, y - 9)
            _refs.Children.Add(t)
            y += 22
        Next
    End Sub

    ' --- Utilitários de desenho ---

    Private Shared Sub AdicionarLinha(destino As Canvas, x1 As Double, y1 As Double, x2 As Double, y2 As Double, cor As Brush, espessura As Double)
        destino.Children.Add(New Line() With {.X1 = x1, .Y1 = y1, .X2 = x2, .Y2 = y2, .Stroke = cor, .StrokeThickness = espessura,
                                              .StrokeStartLineCap = PenLineCap.Round, .StrokeEndLineCap = PenLineCap.Round})
    End Sub

    Private Shared Function Texto(conteudo As String, tamanho As Double, cor As Brush) As TextBlock
        Return New TextBlock() With {.Text = conteudo, .FontSize = tamanho, .Foreground = cor}
    End Function

    ' Botão redondo com ícone (Segoe MDL2 Assets) que muda de cor ao passar o mouse
    Private Shared Function CriarBotao(glifo As Integer, dica As String, corHover As SolidColorBrush, acao As Action,
                                       Optional tamanho As Double = 32) As Border
        Dim normal = Paleta.Pincel(Color.FromArgb(32, 255, 255, 255))
        Dim hover = Paleta.ComAlfa(corHover, 200)
        Dim icone As New TextBlock() With {.Text = ChrW(glifo).ToString(), .FontFamily = New FontFamily("Segoe MDL2 Assets"),
                                           .FontSize = tamanho * 0.42, .Foreground = Brushes.White,
                                           .HorizontalAlignment = HorizontalAlignment.Center, .VerticalAlignment = VerticalAlignment.Center}
        Dim b As New Border() With {.Width = tamanho, .Height = tamanho, .CornerRadius = New CornerRadius(tamanho / 2),
                                    .Background = normal, .Cursor = Cursors.Hand, .ToolTip = dica, .Child = icone}
        AddHandler b.MouseEnter, Sub() b.Background = hover
        AddHandler b.MouseLeave, Sub() b.Background = normal
        AddHandler b.MouseLeftButtonUp, Sub(s, e)
                                            e.Handled = True
                                            acao()
                                        End Sub
        Return b
    End Function

    Private Sub AtualizarTextos()
        Dim v = _pistas(0).Velocidade
        If v > 0 Then
            _valor.Text = v.ToString("F1")
            _secundario.Text = $"{v / 10:F2} cm/s  ·  {v * 0.06:F2} m/min"
        Else
            _valor.Text = "—"
            _secundario.Text = "Preencha passo e velocidade"
        End If
        _dica.Text = "Calibre com uma folha A4: ← → ou roda do mouse (Shift = maior)" & vbLf &
                     $"Escala: {_pxPorMm / PxPorMmNominal:P1} do nominal  ·  R restaura  ·  Esc fecha"
    End Sub
End Class
