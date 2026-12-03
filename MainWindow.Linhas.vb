Imports System.Windows.Media.Imaging

' --- LINHAS E FORMAS DE REFERÊNCIA ---
' Desenhadas sobre o vídeo, por vídeo, só na tela: não entram na exportação e somem ao fechar o programa.
' Com o botão ligado: clique seleciona, arrastar move. Linha/seta: as pontas giram e esticam.
' Formas: a ponta do canto redimensiona e a de cima gira. Shift prende a rotação de 15 em 15°
' (e no canto deixa largura = altura). O painel ajusta cor, espessura, altura e preenchimento.
' Criação por dois cliques: linha/seta = começo e fim; retângulo, círculo e triângulo = dois cantos opostos
' (Shift: linha de 15 em 15°, forma quadrada). Texto = um clique no lugar desejado.
Partial Class MainWindow

    Private Shared ReadOnly CoresLinha As Color() = {
        Color.FromRgb(&HFF, &H3B, &H30),   ' vermelho
        Color.FromRgb(&HFF, &HCC, &H0),    ' amarelo
        Color.FromRgb(&H34, &HC7, &H59),   ' verde
        Color.FromRgb(&H32, &HAD, &HE6),   ' azul-claro
        Color.FromRgb(&HFF, &H2D, &H92),   ' rosa
        Colors.White,
        Colors.Black}

    Private Const DISTANCIA_GIRO As Double = 26    ' px entre a borda de cima da forma e a ponta de girar

    Private modoLinhas As Boolean = False
    Private linhaSelecionada As LinhaReferencia = Nothing
    Private arrasteLinha As String = ""            ' "corpo", "p1", "p2" (linha/seta), "canto", "giro" (formas)
    Private arrasteInicio As Point
    Private arrasteX0 As Double, arrasteY0 As Double
    Private atualizandoPainelLinhas As Boolean = False
    Private ultimaCorLinha As Color = CoresLinha(0)
    Private ultimaEspessuraLinha As Double = 3

    ' Criação por dois cliques (pontos em frações do vídeo)
    Private criandoLinhaTipo As TipoForma? = Nothing
    Private criandoLinhaP1 As Point? = Nothing
    Private criandoLinhaMouse As Point? = Nothing

    Private Function LinhasDoVideo() As List(Of LinhaReferencia)
        Return If(videoAtual IsNot Nothing, videoAtual.LinhasReferencia, Nothing)
    End Function

    ' Retângulo ocupado pela imagem do vídeo dentro da camada (Stretch=Uniform, centralizado)
    Private Function AreaVideoLinhas() As Rect
        Dim cw = cnvLinhas.ActualWidth, ch = cnvLinhas.ActualHeight
        If cw <= 0 OrElse ch <= 0 Then Return Rect.Empty
        Dim vw As Double = VisualizadorVideo.NaturalVideoWidth, vh As Double = VisualizadorVideo.NaturalVideoHeight
        ' Imagem aberta: vale o tamanho dela, não o do último vídeo tocado
        If videoAtual IsNot Nothing AndAlso videoAtual.EhImagem Then vw = 0 : vh = 0
        If vw <= 0 OrElse vh <= 0 Then
            Dim src = TryCast(imgFrameBuffer.Source, BitmapSource)
            If src IsNot Nothing Then vw = src.PixelWidth : vh = src.PixelHeight
        End If
        If vw <= 0 OrElse vh <= 0 Then Return New Rect(0, 0, cw, ch)
        Dim s = Math.Min(cw / vw, ch / vh)
        Dim w = vw * s, h = vh * s
        ' Imagem com zoom/pan: a área ampliada e deslocada (linhas e medidas acompanham a imagem)
        If videoAtual IsNot Nothing Then
            Dim z = videoAtual.ZoomImagem
            Dim cx = cw / 2 + videoAtual.PanXImagem * w, cy = ch / 2 + videoAtual.PanYImagem * h
            Return New Rect(cx - w * z / 2, cy - h * z / 2, w * z, h * z)
        End If
        Return New Rect((cw - w) / 2, (ch - h) / 2, w, h)
    End Function

    Private Shared Function Centro(l As LinhaReferencia, area As Rect) As Point
        Return New Point(area.X + l.X * area.Width, area.Y + l.Y * area.Height)
    End Function

    ' Ponto local da forma (origem no centro, eixos girados com ela) em pixels da camada
    Private Shared Function ParaTela(c As Point, anguloGraus As Double, lx As Double, ly As Double) As Point
        Dim a = anguloGraus * Math.PI / 180
        Dim cs = Math.Cos(a), sn = Math.Sin(a)
        Return New Point(c.X + lx * cs - ly * sn, c.Y + lx * sn + ly * cs)
    End Function

    ' Inverso de ParaTela: ponto da camada no sistema local da forma
    Private Shared Function ParaLocal(c As Point, anguloGraus As Double, p As Point) As Point
        Dim a = -anguloGraus * Math.PI / 180
        Dim dx = p.X - c.X, dy = p.Y - c.Y
        Return New Point(dx * Math.Cos(a) - dy * Math.Sin(a), dx * Math.Sin(a) + dy * Math.Cos(a))
    End Function

    ' Pontas da linha/seta em pixels da camada: (0) início, (1) fim (onde fica a cabeça da seta)
    Private Shared Function PontasLinha(l As LinhaReferencia, area As Rect) As Point()
        Dim c = Centro(l, area)
        Dim meio = l.Comprimento * area.Width / 2
        Return {ParaTela(c, l.Angulo, -meio, 0), ParaTela(c, l.Angulo, meio, 0)}
    End Function

    Private Shared Function NovaLinhaShape(p0 As Point, p1 As Point, pincel As Brush, espessura As Double) As Shapes.Line
        Return New Shapes.Line() With {
            .X1 = p0.X, .Y1 = p0.Y, .X2 = p1.X, .Y2 = p1.Y,
            .Stroke = pincel, .StrokeThickness = espessura,
            .StrokeStartLineCap = PenLineCap.Round, .StrokeEndLineCap = PenLineCap.Round,
            .IsHitTestVisible = False}
    End Function

    ' Desenho de uma linha ou seta (traço + cabeça), já adicionado à camada
    Private Sub DesenharTraco(l As LinhaReferencia, p As Point(), pincel As Brush, espessura As Double, Optional opacidade As Double = 1,
                              Optional tracejado As Boolean = False)
        Dim fimTraco = p(1)
        If l.Tipo = TipoForma.Seta Then
            Dim dx = p(1).X - p(0).X, dy = p(1).Y - p(0).Y
            Dim compr = Math.Sqrt(dx * dx + dy * dy)
            If compr > 0.5 Then
                Dim ux = dx / compr, uy = dy / compr
                Dim cabeca = Math.Min(compr, Math.Max(12, l.Espessura * 3.5))
                Dim meiaLarg = cabeca * 0.6
                Dim baseX = p(1).X - ux * cabeca, baseY = p(1).Y - uy * cabeca
                Dim ponta As New Shapes.Polygon() With {
                    .Points = New PointCollection({p(1), New Point(baseX - uy * meiaLarg, baseY + ux * meiaLarg),
                                                   New Point(baseX + uy * meiaLarg, baseY - ux * meiaLarg)}),
                    .Fill = If(tracejado, Nothing, pincel), .Stroke = pincel, .StrokeThickness = If(tracejado, espessura, 1),
                    .StrokeLineJoin = PenLineJoin.Round, .Opacity = opacidade, .IsHitTestVisible = False}
                If tracejado Then ponta.StrokeDashArray = New DoubleCollection({1, 1})
                cnvLinhas.Children.Add(ponta)
                ' O traço termina dentro da cabeça, para a ponta ficar fina
                fimTraco = New Point(baseX + ux * cabeca * 0.3, baseY + uy * cabeca * 0.3)
            End If
        End If
        Dim traco = NovaLinhaShape(p(0), fimTraco, pincel, espessura)
        traco.Opacity = opacidade
        If tracejado Then traco.StrokeDashArray = New DoubleCollection({1, 1})
        cnvLinhas.Children.Add(traco)
    End Sub

    ' Retângulo, elipse ou triângulo posicionado e girado sobre a camada
    Private Shared Function NovaFormaShape(l As LinhaReferencia, area As Rect, traco As Brush, espessura As Double, preenchimento As Brush) As Shapes.Shape
        Dim w = Math.Max(2, l.Comprimento * area.Width), h = Math.Max(2, l.Altura * area.Width)
        Dim forma As Shapes.Shape
        Select Case l.Tipo
            Case TipoForma.Elipse
                forma = New Shapes.Ellipse()
            Case TipoForma.Triangulo
                forma = New Shapes.Polygon() With {
                    .Points = New PointCollection({New Point(w / 2, 0), New Point(w, h), New Point(0, h)}),
                    .StrokeLineJoin = PenLineJoin.Round}
            Case Else
                forma = New Shapes.Rectangle()
        End Select
        forma.Width = w
        forma.Height = h
        forma.Stroke = traco
        forma.StrokeThickness = espessura
        forma.Fill = preenchimento
        forma.IsHitTestVisible = False
        forma.RenderTransform = New RotateTransform(l.Angulo, w / 2, h / 2)
        Dim c = Centro(l, area)
        Canvas.SetLeft(forma, c.X - w / 2)
        Canvas.SetTop(forma, c.Y - h / 2)
        Return forma
    End Function

    Private Function NovaPonta(l As LinhaReferencia, pos As Point, tipo As String, dica As String, cursor As Cursor) As Shapes.Ellipse
        Dim ponta As New Shapes.Ellipse() With {
            .Width = 14, .Height = 14, .Fill = Brushes.White,
            .Stroke = Paleta.Pincel(l.Cor), .StrokeThickness = 3,
            .Cursor = cursor, .Tag = tipo, .ToolTip = dica}
        Canvas.SetLeft(ponta, pos.X - 7)
        Canvas.SetTop(ponta, pos.Y - 7)
        AddHandler ponta.MouseLeftButtonDown, AddressOf LinhaPonta_MouseLeftButtonDown
        Return ponta
    End Function

    ' Fundo de formas e textos conforme a opção (transparente, translúcido ou sólido)
    Private Shared Function PincelFundo(l As LinhaReferencia) As Brush
        If Not l.TemFundo OrElse l.Fundo = TipoFundo.Nenhum Then Return Nothing
        Dim c = l.CorFundoEfetiva
        If l.Fundo = TipoFundo.Solido Then Return Paleta.Pincel(c)
        Dim alfa As Byte = If(l.Tipo = TipoForma.Texto, CByte(&HA6), CByte(&H45))
        Return Paleta.Pincel(Color.FromArgb(alfa, c.R, c.G, c.B))
    End Function

    ' Caixa do texto (fundo + letras), posicionada e girada sobre a camada; a medida sai em "tamanho"
    Private Shared Function NovoTexto(l As LinhaReferencia, area As Rect, ByRef tamanho As Size) As Border
        Dim fonte = Math.Max(6, l.Altura * area.Width)
        Dim tb As New TextBlock() With {
            .Text = If(String.IsNullOrEmpty(l.Texto), " ", l.Texto), .Foreground = Paleta.Pincel(l.Cor),
            .FontSize = fonte, .FontWeight = FontWeights.SemiBold, .TextAlignment = TextAlignment.Center,
            .FontFamily = New FontFamily("Segoe UI")}
        If l.Fundo = TipoFundo.Nenhum Then
            ' Sem fundo: sombra discreta para o texto aparecer sobre qualquer imagem
            Dim escuro = (l.Cor.R * 0.299 + l.Cor.G * 0.587 + l.Cor.B * 0.114) < 110
            tb.Effect = New Effects.DropShadowEffect() With {
                .Color = If(escuro, Colors.White, Colors.Black), .BlurRadius = Math.Max(3, fonte * 0.12),
                .ShadowDepth = 0, .Opacity = 0.85}
        End If
        Dim caixa As New Border() With {
            .Child = tb, .Background = PincelFundo(l), .IsHitTestVisible = False,
            .Padding = New Thickness(fonte * 0.3, fonte * 0.08, fonte * 0.3, fonte * 0.12),
            .CornerRadius = New CornerRadius(fonte * 0.15)}
        caixa.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
        tamanho = caixa.DesiredSize
        caixa.RenderTransform = New RotateTransform(l.Angulo, tamanho.Width / 2, tamanho.Height / 2)
        Dim c = Centro(l, area)
        Canvas.SetLeft(caixa, c.X - tamanho.Width / 2)
        Canvas.SetTop(caixa, c.Y - tamanho.Height / 2)
        Return caixa
    End Function

    ' Retângulo girado no lugar do texto: realce da seleção e área de clique
    Private Shared Function NovaMolduraTexto(l As LinhaReferencia, area As Rect, tamanho As Size, folga As Double) As Shapes.Rectangle
        Dim w = tamanho.Width + 2 * folga, h = tamanho.Height + 2 * folga
        Dim r As New Shapes.Rectangle() With {.Width = w, .Height = h, .IsHitTestVisible = False,
                                               .RenderTransform = New RotateTransform(l.Angulo, w / 2, h / 2)}
        Dim c = Centro(l, area)
        Canvas.SetLeft(r, c.X - w / 2)
        Canvas.SetTop(r, c.Y - h / 2)
        Return r
    End Function

    ' Ponta de girar (acima, com haste) e ponta do canto de uma forma/texto de largura w e altura h
    Private Sub DesenharPontasForma(l As LinhaReferencia, area As Rect, w As Double, h As Double, dicaCanto As String)
        Dim c = Centro(l, area)
        Dim topo = ParaTela(c, l.Angulo, 0, -h / 2)
        Dim giro = ParaTela(c, l.Angulo, 0, -h / 2 - DISTANCIA_GIRO)
        Dim haste = NovaLinhaShape(topo, giro, Brushes.White, 1.5)
        haste.Opacity = 0.8
        cnvLinhas.Children.Add(haste)
        cnvLinhas.Children.Add(NovaPonta(l, giro, "giro", "Arraste para girar (Shift: de 15 em 15°)", Cursors.Hand))
        cnvLinhas.Children.Add(NovaPonta(l, ParaTela(c, l.Angulo, w / 2, h / 2), "canto", dicaCanto, Cursors.SizeNWSE))
    End Sub

    Private Sub DesenharLinhasReferencia()
        If cnvLinhas Is Nothing Then Return
        cnvLinhas.Children.Clear()
        ' Fora do modo de edição a camada não pega cliques (o clique no vídeo continua dando play/pausa)
        cnvLinhas.IsHitTestVisible = modoLinhas
        cnvLinhas.Background = If(modoLinhas, Brushes.Transparent, Nothing)

        Dim lista = LinhasDoVideo()
        If lista Is Nothing OrElse (lista.Count = 0 AndAlso Not criandoLinhaTipo.HasValue) Then Return
        Dim area = AreaVideoLinhas()
        If area.IsEmpty Then Return

        ' Criando: o 1º ponto fica marcado e a forma acompanha o mouse até o 2º clique
        Dim itens As New List(Of LinhaReferencia)(lista)
        Dim criando = criandoLinhaTipo.HasValue
        If criando AndAlso criandoLinhaP1.HasValue Then
            Dim pp = PontoMedida(area, criandoLinhaP1.Value.X, criandoLinhaP1.Value.Y)
            Dim ponto As New Shapes.Ellipse() With {
                .Width = 12, .Height = 12, .Fill = Brushes.White, .Stroke = Paleta.Pincel(ultimaCorLinha), .StrokeThickness = 3,
                .IsHitTestVisible = False}
            Canvas.SetLeft(ponto, pp.X - 6)
            Canvas.SetTop(ponto, pp.Y - 6)
            cnvLinhas.Children.Add(ponto)
            If criandoLinhaMouse.HasValue Then
                Dim previa = NovaFormaDe2Pontos(criandoLinhaTipo.Value, criandoLinhaP1.Value, criandoLinhaMouse.Value, area)
                previa.Cor = ultimaCorLinha
                previa.Espessura = ultimaEspessuraLinha
                itens.Add(previa)
            End If
        End If

        For Each l In itens
            If Not l.Visivel Then Continue For
            Dim selecionada = modoLinhas AndAlso Not criando AndAlso l Is linhaSelecionada
            Dim pincel = Paleta.Pincel(l.Cor)

            If l.Tipo = TipoForma.Texto Then
                Dim tamanho As Size
                Dim caixa = NovoTexto(l, area, tamanho)
                If selecionada Then
                    Dim realce = NovaMolduraTexto(l, area, tamanho, 4)
                    realce.Stroke = Brushes.White
                    realce.StrokeThickness = 1.5
                    realce.StrokeDashArray = New DoubleCollection({3, 2})
                    realce.Opacity = 0.8
                    cnvLinhas.Children.Add(realce)
                End If
                cnvLinhas.Children.Add(caixa)

                If modoLinhas AndAlso Not criando Then
                    Dim alvo = NovaMolduraTexto(l, area, tamanho, 4)
                    alvo.Fill = Brushes.Transparent
                    alvo.IsHitTestVisible = True
                    alvo.Cursor = Cursors.SizeAll
                    alvo.Tag = l
                    alvo.ToolTip = "Arraste para mover"
                    AddHandler alvo.MouseLeftButtonDown, AddressOf LinhaCorpo_MouseLeftButtonDown
                    cnvLinhas.Children.Add(alvo)
                End If

                If selecionada Then DesenharPontasForma(l, area, tamanho.Width, tamanho.Height, "Arraste para mudar o tamanho da letra")

            ElseIf l.EhForma Then
                If selecionada Then
                    ' Contorno claro tracejado em volta da forma selecionada
                    Dim realce = NovaFormaShape(l, area, Brushes.White, l.Espessura + 6, Nothing)
                    realce.Opacity = 0.45
                    realce.StrokeDashArray = New DoubleCollection({1, 1})
                    cnvLinhas.Children.Add(realce)
                End If
                cnvLinhas.Children.Add(NovaFormaShape(l, area, pincel, l.Espessura, PincelFundo(l)))

                If modoLinhas AndAlso Not criando Then
                    ' Área de clique: contorno largo e o interior inteiro
                    Dim alvo = NovaFormaShape(l, area, Brushes.Transparent, Math.Max(16, l.Espessura + 12), Brushes.Transparent)
                    alvo.IsHitTestVisible = True
                    alvo.Cursor = Cursors.SizeAll
                    alvo.Tag = l
                    alvo.ToolTip = "Arraste para mover"
                    AddHandler alvo.MouseLeftButtonDown, AddressOf LinhaCorpo_MouseLeftButtonDown
                    cnvLinhas.Children.Add(alvo)
                End If

                If selecionada Then
                    DesenharPontasForma(l, area, l.Comprimento * area.Width, l.Altura * area.Width,
                                        "Arraste para redimensionar (Shift: largura = altura)")
                End If
            Else
                Dim p = PontasLinha(l, area)
                If selecionada Then DesenharTraco(l, p, Brushes.White, l.Espessura + 6, 0.45, True)
                DesenharTraco(l, p, pincel, l.Espessura)

                If modoLinhas AndAlso Not criando Then
                    ' Área de clique mais larga que o traço, para linhas finas serem fáceis de pegar
                    Dim alvo = NovaLinhaShape(p(0), p(1), Brushes.Transparent, Math.Max(16, l.Espessura + 12))
                    alvo.IsHitTestVisible = True
                    alvo.Cursor = Cursors.SizeAll
                    alvo.Tag = l
                    alvo.ToolTip = "Arraste para mover"
                    AddHandler alvo.MouseLeftButtonDown, AddressOf LinhaCorpo_MouseLeftButtonDown
                    cnvLinhas.Children.Add(alvo)
                End If

                If selecionada Then
                    Const DICA_PONTA = "Arraste para girar e esticar (Shift: de 15 em 15°)"
                    cnvLinhas.Children.Add(NovaPonta(l, p(0), "p1", DICA_PONTA, Cursors.Cross))
                    cnvLinhas.Children.Add(NovaPonta(l, p(1), "p2", DICA_PONTA, Cursors.Cross))
                End If
            End If
        Next
    End Sub

    ' --- Painel ---

    Private Sub MontarCoresLinha()
        For Each par In {Tuple.Create(wrapCoresLinha, False), Tuple.Create(wrapCoresFundo, True)}
            par.Item1.Children.Clear()
            For Each c In CoresLinha
                Dim amostra As New Border() With {
                    .Width = 20, .Height = 20, .CornerRadius = New CornerRadius(10), .Margin = New Thickness(0, 0, 6, 0),
                    .Background = Paleta.Pincel(c), .BorderThickness = New Thickness(1),
                    .Cursor = Cursors.Hand, .Tag = c}
                amostra.SetResourceReference(Border.BorderBrushProperty, "CorBordaForte")
                If par.Item2 Then
                    AddHandler amostra.MouseLeftButtonDown, AddressOf CorFundoLinha_MouseLeftButtonDown
                Else
                    AddHandler amostra.MouseLeftButtonDown, AddressOf CorLinha_MouseLeftButtonDown
                End If
                par.Item1.Children.Add(amostra)
            Next
        Next
    End Sub

    Private Shared Sub MarcarAmostra(painel As Panel, cor As Color)
        For Each amostra As Border In painel.Children
            Dim marcada = (DirectCast(amostra.Tag, Color) = cor)
            amostra.BorderThickness = New Thickness(If(marcada, 2.5, 1))
            amostra.SetResourceReference(Border.BorderBrushProperty, If(marcada, "CorAzul", "CorBordaForte"))
        Next
    End Sub

    Private Sub AtualizarPainelLinhas()
        If pnlLinhas Is Nothing Then Return
        atualizandoPainelLinhas = True
        Dim lista = LinhasDoVideo()
        Dim qtd = If(lista Is Nothing, 0, lista.Count)
        Dim l = linhaSelecionada
        Dim forma = l IsNot Nothing AndAlso l.EhForma
        Dim texto = l IsNot Nothing AndAlso l.Tipo = TipoForma.Texto
        Dim comFundo = l IsNot Nothing AndAlso l.TemFundo

        pnlAdicionarForma.IsEnabled = videoAtual IsNot Nothing
        btnExcluirLinha.IsEnabled = l IsNot Nothing
        pnlLinhaProps.IsEnabled = l IsNot Nothing
        pnlLinhaProps.Opacity = If(l IsNot Nothing, 1, 0.45)
        ' Cada tipo mostra só os ajustes que fazem sentido para ele
        grdLinhaTexto.Visibility = If(texto, Visibility.Visible, Visibility.Collapsed)
        grdLinhaEspessura.Visibility = If(texto, Visibility.Collapsed, Visibility.Visible)
        grdLinhaAltura.Visibility = If(forma OrElse texto, Visibility.Visible, Visibility.Collapsed)
        lblRotuloAltura.Text = If(texto, "Tamanho", "Altura")
        sldLinhaAltura.Maximum = If(texto, 30, 150)
        grdLinhaFundo.Visibility = If(comFundo, Visibility.Visible, Visibility.Collapsed)
        grdLinhaCorFundo.Visibility = If(comFundo AndAlso l.Fundo <> TipoFundo.Nenhum, Visibility.Visible, Visibility.Collapsed)

        If criandoLinhaTipo.HasValue Then
            Select Case criandoLinhaTipo.Value
                Case TipoForma.Linha, TipoForma.Seta
                    Dim nome = If(criandoLinhaTipo.Value = TipoForma.Seta, "da seta", "da linha")
                    lblLinhasDica.Text = If(criandoLinhaP1.HasValue,
                        $"Clique no ponto final {nome} (Shift prende o ângulo; Esc cancela).",
                        $"Clique no vídeo no ponto inicial {nome} (Esc cancela).")
                Case TipoForma.Texto
                    lblLinhasDica.Text = "Clique no vídeo onde o texto deve ficar (Esc cancela)."
                Case Else
                    lblLinhasDica.Text = If(criandoLinhaP1.HasValue,
                        "Clique no canto oposto (Shift deixa quadrado; Esc cancela).",
                        "Clique no vídeo em um dos cantos da forma (Esc cancela).")
            End Select
        ElseIf qtd = 0 Then
            lblLinhasDica.Text = "Nada neste vídeo ainda. Escolha acima o que adicionar."
        ElseIf l Is Nothing Then
            lblLinhasDica.Text = "Clique num item (no vídeo ou na lista) para editar."
        ElseIf texto Then
            lblLinhasDica.Text = "Arraste para mover; a ponta do canto muda o tamanho e a de cima gira."
        ElseIf forma Then
            lblLinhasDica.Text = "Arraste para mover; a ponta do canto redimensiona e a de cima gira."
        Else
            lblLinhasDica.Text = "Arraste para mover e as pontas para girar e esticar."
        End If

        If l IsNot Nothing Then
            sldLinhaEspessura.Value = l.Espessura
            sldLinhaAltura.Value = Limitar(l.Altura * 100, sldLinhaAltura)
            ' Só reescreve o campo se mudou (não tira o cursor do lugar enquanto se digita)
            If texto AndAlso txtLinhaTexto.Text <> l.Texto Then txtLinhaTexto.Text = l.Texto
            rbFundoNenhum.IsChecked = (l.Fundo = TipoFundo.Nenhum)
            rbFundoTranslucido.IsChecked = (l.Fundo = TipoFundo.Translucido)
            rbFundoSolido.IsChecked = (l.Fundo = TipoFundo.Solido)
            MarcarAmostra(wrapCoresLinha, l.Cor)
            MarcarAmostra(wrapCoresFundo, l.CorFundoEfetiva)
        End If
        ' Saiu do texto com o cursor no campo: devolve o teclado aos atalhos do player
        If Not texto AndAlso txtLinhaTexto.IsKeyboardFocusWithin Then Keyboard.ClearFocus()
        AtualizarTextosLinha()
        MontarListaLinhas()
        atualizandoPainelLinhas = False
    End Sub

    Private Shared Function Limitar(valor As Double, s As Slider) As Double
        Return Math.Max(s.Minimum, Math.Min(s.Maximum, valor))
    End Function

    Private Sub AtualizarTextosLinha()
        Dim l = linhaSelecionada
        lblLinhaEspessura.Text = If(l Is Nothing, "", $"{l.Espessura:0} px")
        lblLinhaAltura.Text = If(l Is Nothing, "", If(l.Tipo = TipoForma.Texto, $"{l.Altura * 100:0.#}%", $"{l.Altura * 100:0}%"))
    End Sub

    Private Shared Function ResumoLinha(l As LinhaReferencia) As String
        If l.Tipo = TipoForma.Texto Then
            Dim t = If(l.Texto, "").Replace(vbCr, "").Replace(vbLf, " ").Trim()
            If t.Length > 14 Then t = t.Substring(0, 13) & "…"
            Return ChrW(&H201C) & t & ChrW(&H201D)   ' aspas curvas (no VB elas fechariam a string literal)
        End If
        If l.EhForma Then Return $"{l.Comprimento * 100:0}×{l.Altura * 100:0}% · {l.Angulo:0}°"
        Return $"{l.Angulo:0}° · {l.Comprimento * 100:0}%"
    End Function

    ' Lista das formas do vídeo: bolinha da cor, nome, medidas, olho (ocultar) e lixeira
    Private Sub MontarListaLinhas()
        pnlListaLinhas.Children.Clear()
        Dim lista = LinhasDoVideo()
        If lista Is Nothing OrElse lista.Count = 0 Then
            svListaLinhas.Visibility = Visibility.Collapsed
            Return
        End If
        svListaLinhas.Visibility = Visibility.Visible

        Dim estiloBotao = DirectCast(FindResource("BotaoListaLinha"), Style)
        Dim contagem As New Dictionary(Of TipoForma, Integer)()
        For i = 0 To lista.Count - 1
            Dim l = lista(i)
            Dim selecionada = l Is linhaSelecionada
            Dim opaco = If(l.Visivel, 1.0, 0.45)
            ' Numeração por tipo: Linha 1, Linha 2, Seta 1…
            Dim n As Integer = 0
            contagem.TryGetValue(l.Tipo, n)
            n += 1
            contagem(l.Tipo) = n

            Dim grade As New Grid()
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = New GridLength(1, GridUnitType.Star)})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})

            Dim bolinha As New Border() With {
                .Width = 10, .Height = 10, .CornerRadius = New CornerRadius(5), .Margin = New Thickness(0, 0, 8, 0),
                .Background = Paleta.Pincel(l.Cor), .BorderThickness = New Thickness(1),
                .VerticalAlignment = VerticalAlignment.Center, .Opacity = opaco}
            bolinha.SetResourceReference(Border.BorderBrushProperty, "CorBordaForte")
            grade.Children.Add(bolinha)

            Dim nome As New TextBlock() With {
                .Text = $"{l.NomeTipo} {n}", .FontSize = 11.5, .Opacity = opaco,
                .FontWeight = If(selecionada, FontWeights.SemiBold, FontWeights.Normal), .VerticalAlignment = VerticalAlignment.Center}
            nome.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto")
            Grid.SetColumn(nome, 1)
            grade.Children.Add(nome)

            Dim info As New TextBlock() With {
                .Text = ResumoLinha(l),
                .FontSize = 10.5, .Margin = New Thickness(6, 0, 4, 0), .VerticalAlignment = VerticalAlignment.Center, .Opacity = opaco}
            info.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSecundario")
            Grid.SetColumn(info, 2)
            grade.Children.Add(info)

            Dim btnOlho As New Button() With {
                .Style = estiloBotao, .Tag = l,
                .Content = If(l.Visivel, ChrW(&HE7B3).ToString(), ChrW(&HED1A).ToString()),
                .ToolTip = If(l.Visivel, "Ocultar", "Mostrar")}
            AddHandler btnOlho.Click, AddressOf BtnOlhoLinha_Click
            Grid.SetColumn(btnOlho, 3)
            grade.Children.Add(btnOlho)

            Dim btnLixo As New Button() With {
                .Style = estiloBotao, .Tag = l, .Content = ChrW(&HE74D).ToString(),
                .ToolTip = "Excluir"}
            btnLixo.SetResourceReference(Control.ForegroundProperty, "CorVermelho")
            AddHandler btnLixo.Click, AddressOf BtnLixoLinha_Click
            Grid.SetColumn(btnLixo, 4)
            grade.Children.Add(btnLixo)

            Dim linhaLista As New Border() With {
                .Child = grade, .Padding = New Thickness(8, 3, 3, 3), .CornerRadius = New CornerRadius(8),
                .Margin = New Thickness(0, 0, 0, 2), .Cursor = Cursors.Hand, .Tag = l,
                .Background = Brushes.Transparent, .ToolTip = "Clique para selecionar"}
            If selecionada Then linhaLista.SetResourceReference(Border.BackgroundProperty, "CorFundoCinza")
            AddHandler linhaLista.MouseLeftButtonDown, AddressOf ItemListaLinha_MouseLeftButtonDown
            pnlListaLinhas.Children.Add(linhaLista)
        Next
    End Sub

    ' Clique num item da lista: seleciona (uma forma oculta volta a aparecer)
    Private Sub ItemListaLinha_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        Dim l = TryCast(DirectCast(sender, FrameworkElement).Tag, LinhaReferencia)
        If l Is Nothing Then Return
        l.Visivel = True
        linhaSelecionada = If(linhaSelecionada Is l, Nothing, l)
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub BtnOlhoLinha_Click(sender As Object, e As RoutedEventArgs)
        Dim l = TryCast(DirectCast(sender, FrameworkElement).Tag, LinhaReferencia)
        If l Is Nothing Then Return
        l.Visivel = Not l.Visivel
        ' Oculta não fica selecionada (não dá para arrastar o que não aparece)
        If Not l.Visivel AndAlso linhaSelecionada Is l Then linhaSelecionada = Nothing
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub BtnLixoLinha_Click(sender As Object, e As RoutedEventArgs)
        Dim l = TryCast(DirectCast(sender, FrameworkElement).Tag, LinhaReferencia)
        Dim lista = LinhasDoVideo()
        If l Is Nothing OrElse lista Is Nothing Then Return
        lista.Remove(l)
        If linhaSelecionada Is l Then linhaSelecionada = Nothing
        arrasteLinha = ""
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub BtnLinhas_Checked(sender As Object, e As RoutedEventArgs)
        ' Os dois painéis ocupam o mesmo canto: só um modo de cada vez
        If btnMedidas.IsChecked = True Then btnMedidas.IsChecked = False
        modoLinhas = True
        pnlLinhas.Visibility = Visibility.Visible
        If wrapCoresLinha.Children.Count = 0 Then MontarCoresLinha()
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub BtnLinhas_Unchecked(sender As Object, e As RoutedEventArgs)
        modoLinhas = False
        CancelarCriacaoLinha()
        linhaSelecionada = Nothing
        arrasteLinha = ""
        pnlLinhas.Visibility = Visibility.Collapsed
        DesenharLinhasReferencia()
    End Sub

    ' Troca de vídeo: cada vídeo tem as próprias formas
    Private Sub AtualizarLinhasDoVideo()
        If btnLinhas Is Nothing Then Return
        CancelarCriacaoLinha()
        linhaSelecionada = Nothing
        arrasteLinha = ""
        btnLinhas.IsEnabled = videoAtual IsNot Nothing
        If videoAtual Is Nothing Then btnLinhas.IsChecked = False
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub BtnAdicionarForma_Click(sender As Object, e As RoutedEventArgs)
        Dim lista = LinhasDoVideo()
        If lista Is Nothing Then Return
        Dim tipo = TipoForma.Linha
        If sender Is btnAddSeta Then
            tipo = TipoForma.Seta
        ElseIf sender Is btnAddRetangulo Then
            tipo = TipoForma.Retangulo
        ElseIf sender Is btnAddElipse Then
            tipo = TipoForma.Elipse
        ElseIf sender Is btnAddTriangulo Then
            tipo = TipoForma.Triangulo
        ElseIf sender Is btnAddTexto Then
            tipo = TipoForma.Texto
        End If
        ' Clicar de novo no mesmo botão cancela a criação em andamento
        If criandoLinhaTipo.HasValue AndAlso criandoLinhaTipo.Value = tipo Then
            CancelarCriacaoLinha()
            Return
        End If
        ' Começa a criar: o 1º clique no vídeo define o começo e o 2º o fim (texto: um clique só)
        criandoLinhaTipo = tipo
        criandoLinhaP1 = Nothing
        criandoLinhaMouse = Nothing
        linhaSelecionada = Nothing
        If DigitandoTextoLinha() Then Keyboard.ClearFocus()
        cnvLinhas.Cursor = Cursors.Cross
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub CancelarCriacaoLinha()
        If Not criandoLinhaTipo.HasValue Then Return
        criandoLinhaTipo = Nothing
        criandoLinhaP1 = Nothing
        criandoLinhaMouse = Nothing
        If cnvLinhas IsNot Nothing Then cnvLinhas.ClearValue(FrameworkElement.CursorProperty)
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    ' Ponto do clique em fração do vídeo (preso dentro dele). Com Shift e o 1º ponto definido:
    ' linha/seta prende o ângulo em 15°; formas ficam quadradas.
    Private Function PontoDeCriacaoLinha(pos As Point, area As Rect) As Point
        If criandoLinhaP1.HasValue AndAlso criandoLinhaTipo.HasValue AndAlso criandoLinhaTipo.Value <> TipoForma.Texto AndAlso
           Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) Then
            Dim ini = PontoMedida(area, criandoLinhaP1.Value.X, criandoLinhaP1.Value.Y)
            Dim vx = pos.X - ini.X, vy = pos.Y - ini.Y
            If criandoLinhaTipo.Value = TipoForma.Linha OrElse criandoLinhaTipo.Value = TipoForma.Seta Then
                Dim compr = Math.Sqrt(vx * vx + vy * vy)
                Dim ang = Math.Round(Math.Atan2(vy, vx) / (Math.PI / 12)) * (Math.PI / 12)
                vx = Math.Cos(ang) * compr : vy = Math.Sin(ang) * compr
            Else
                Dim lado = Math.Max(Math.Abs(vx), Math.Abs(vy))
                vx = If(vx < 0, -lado, lado) : vy = If(vy < 0, -lado, lado)
            End If
            pos = New Point(ini.X + vx, ini.Y + vy)
        End If
        Return New Point(Math.Max(0, Math.Min(1, (pos.X - area.X) / area.Width)),
                         Math.Max(0, Math.Min(1, (pos.Y - area.Y) / area.Height)))
    End Function

    ' Forma definida por dois pontos (frações do vídeo): linha/seta vão de um ao outro;
    ' as demais ocupam o retângulo cujos cantos opostos são os dois pontos
    Private Shared Function NovaFormaDe2Pontos(tipo As TipoForma, p1 As Point, p2 As Point, area As Rect) As LinhaReferencia
        Dim l As New LinhaReferencia() With {.Tipo = tipo, .X = (p1.X + p2.X) / 2, .Y = (p1.Y + p2.Y) / 2}
        Dim dx = (p2.X - p1.X) * area.Width, dy = (p2.Y - p1.Y) * area.Height
        If tipo = TipoForma.Linha OrElse tipo = TipoForma.Seta Then
            l.Comprimento = Math.Max(4, Math.Sqrt(dx * dx + dy * dy)) / area.Width
            l.Angulo = NormalizarAngulo(Math.Atan2(dy, dx) * 180 / Math.PI)
        Else
            l.Comprimento = Math.Max(6, Math.Abs(dx)) / area.Width
            l.Altura = Math.Max(6, Math.Abs(dy)) / area.Width
        End If
        Return l
    End Function

    ' Clique na tela durante a criação: o 1º define o começo; o 2º define o fim e cria (texto: o 1º já cria)
    Private Sub ClicarCriacaoLinha(pos As Point)
        Dim area = AreaVideoLinhas()
        Dim lista = LinhasDoVideo()
        If area.IsEmpty OrElse area.Width <= 0 OrElse area.Height <= 0 OrElse lista Is Nothing Then Return
        Dim tipo = criandoLinhaTipo.Value
        Dim p = PontoDeCriacaoLinha(pos, area)
        Dim nova As LinhaReferencia

        If tipo = TipoForma.Texto Then
            nova = New LinhaReferencia() With {.Tipo = TipoForma.Texto, .X = p.X, .Y = p.Y, .Altura = 0.05, .Texto = "Texto"}
        Else
            If Not criandoLinhaP1.HasValue Then
                criandoLinhaP1 = p
                criandoLinhaMouse = Nothing
                DesenharLinhasReferencia()
                AtualizarPainelLinhas()
                Return
            End If
            ' Dois cliques no mesmo lugar não formam nada: espera outro ponto
            Dim a = PontoMedida(area, criandoLinhaP1.Value.X, criandoLinhaP1.Value.Y), b = PontoMedida(area, p.X, p.Y)
            If Math.Abs(a.X - b.X) < 4 AndAlso Math.Abs(a.Y - b.Y) < 4 Then Return
            nova = NovaFormaDe2Pontos(tipo, criandoLinhaP1.Value, p, area)
        End If
        nova.Cor = ultimaCorLinha
        nova.Espessura = ultimaEspessuraLinha

        lista.Add(nova)
        criandoLinhaTipo = Nothing
        criandoLinhaP1 = Nothing
        criandoLinhaMouse = Nothing
        cnvLinhas.ClearValue(FrameworkElement.CursorProperty)
        linhaSelecionada = nova
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
        ' Texto novo: já deixa o campo pronto para digitar por cima
        If nova.Tipo = TipoForma.Texto Then
            Dispatcher.BeginInvoke(Threading.DispatcherPriority.Input, Sub()
                                                                            txtLinhaTexto.Focus()
                                                                            txtLinhaTexto.SelectAll()
                                                                        End Sub)
        End If
    End Sub

    Private Sub TxtLinhaTexto_TextChanged(sender As Object, e As TextChangedEventArgs)
        If atualizandoPainelLinhas OrElse linhaSelecionada Is Nothing OrElse linhaSelecionada.Tipo <> TipoForma.Texto Then Return
        linhaSelecionada.Texto = txtLinhaTexto.Text
        DesenharLinhasReferencia()
        MontarListaLinhas()
    End Sub

    Private Sub RbFundoLinha_Checked(sender As Object, e As RoutedEventArgs)
        If atualizandoPainelLinhas OrElse linhaSelecionada Is Nothing Then Return
        linhaSelecionada.Fundo = If(sender Is rbFundoSolido, TipoFundo.Solido,
                                 If(sender Is rbFundoTranslucido, TipoFundo.Translucido, TipoFundo.Nenhum))
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub CorFundoLinha_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        If linhaSelecionada Is Nothing Then Return
        linhaSelecionada.CorFundo = DirectCast(DirectCast(sender, Border).Tag, Color)
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    ' Com o cursor no campo de texto, as teclas são do campo (não viram atalhos do player)
    Private Function DigitandoTextoLinha() As Boolean
        Return txtLinhaTexto IsNot Nothing AndAlso txtLinhaTexto.IsKeyboardFocusWithin
    End Function

    Private Sub BtnExcluirLinha_Click(sender As Object, e As RoutedEventArgs)
        ExcluirLinhaSelecionada()
    End Sub

    Private Function ExcluirLinhaSelecionada() As Boolean
        Dim lista = LinhasDoVideo()
        If lista Is Nothing OrElse linhaSelecionada Is Nothing Then Return False
        lista.Remove(linhaSelecionada)
        linhaSelecionada = Nothing
        arrasteLinha = ""
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
        Return True
    End Function

    Private Sub CorLinha_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        If linhaSelecionada Is Nothing Then Return
        Dim cor = DirectCast(DirectCast(sender, Border).Tag, Color)
        linhaSelecionada.Cor = cor
        ultimaCorLinha = cor
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub SldLinha_ValueChanged(sender As Object, e As RoutedPropertyChangedEventArgs(Of Double))
        If atualizandoPainelLinhas OrElse linhaSelecionada Is Nothing Then Return
        If sender Is sldLinhaEspessura Then
            linhaSelecionada.Espessura = Math.Round(sldLinhaEspessura.Value)
            ultimaEspessuraLinha = linhaSelecionada.Espessura
        ElseIf sender Is sldLinhaAltura Then
            linhaSelecionada.Altura = sldLinhaAltura.Value / 100.0
        End If
        DesenharLinhasReferencia()
        AtualizarTextosLinha()
        MontarListaLinhas()
    End Sub

    ' Cliques no painel não chegam ao vídeo (que alternaria play/pausa)
    Private Sub PnlLinhas_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
    End Sub

    ' --- Mouse na camada ---

    Private Sub CnvLinhas_SizeChanged(sender As Object, e As SizeChangedEventArgs)
        AplicarZoomImagem()
        DesenharLinhasReferencia()
    End Sub

    ' Clique fora das formas: tira a seleção (e não dá play/pausa)
    Private Sub CnvLinhas_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        If DigitandoTextoLinha() Then Keyboard.ClearFocus()
        If criandoLinhaTipo.HasValue Then
            ClicarCriacaoLinha(e.GetPosition(cnvLinhas))
            Return
        End If
        If linhaSelecionada IsNot Nothing Then
            linhaSelecionada = Nothing
            DesenharLinhasReferencia()
            AtualizarPainelLinhas()
        End If
    End Sub

    Private Sub LinhaCorpo_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        Dim l = TryCast(DirectCast(sender, FrameworkElement).Tag, LinhaReferencia)
        If l Is Nothing Then Return
        If DigitandoTextoLinha() Then Keyboard.ClearFocus()
        linhaSelecionada = l
        arrasteLinha = "corpo"
        arrasteInicio = e.GetPosition(cnvLinhas)
        arrasteX0 = l.X
        arrasteY0 = l.Y
        cnvLinhas.CaptureMouse()
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub LinhaPonta_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        If linhaSelecionada Is Nothing Then Return
        arrasteLinha = CStr(DirectCast(sender, FrameworkElement).Tag)
        ' Texto: o canto escala a letra na proporção da distância ao centro (guarda o ponto de partida)
        If arrasteLinha = "canto" AndAlso linhaSelecionada.Tipo = TipoForma.Texto Then
            Dim area = AreaVideoLinhas()
            Dim tamanho As Size
            NovoTexto(linhaSelecionada, area, tamanho)
            arrasteTamanho0 = linhaSelecionada.Altura
            arrasteDistancia0 = Math.Max(1, Math.Sqrt((tamanho.Width / 2) ^ 2 + (tamanho.Height / 2) ^ 2))
        End If
        cnvLinhas.CaptureMouse()
    End Sub

    Private arrasteTamanho0 As Double, arrasteDistancia0 As Double

    Private Sub CnvLinhas_MouseMove(sender As Object, e As MouseEventArgs)
        ' Criando: depois do 1º clique a forma acompanha o mouse
        If criandoLinhaTipo.HasValue Then
            Dim areaC = AreaVideoLinhas()
            If criandoLinhaP1.HasValue AndAlso Not areaC.IsEmpty AndAlso areaC.Width > 0 AndAlso areaC.Height > 0 Then
                criandoLinhaMouse = PontoDeCriacaoLinha(e.GetPosition(cnvLinhas), areaC)
                DesenharLinhasReferencia()
            End If
            Return
        End If
        If arrasteLinha = "" OrElse linhaSelecionada Is Nothing OrElse e.LeftButton <> MouseButtonState.Pressed Then Return
        Dim area = AreaVideoLinhas()
        If area.IsEmpty OrElse area.Width <= 0 OrElse area.Height <= 0 Then Return
        Dim l = linhaSelecionada
        Dim pos = e.GetPosition(cnvLinhas)
        Dim shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)

        Select Case arrasteLinha
            Case "corpo"
                l.X = Math.Max(0, Math.Min(1, arrasteX0 + (pos.X - arrasteInicio.X) / area.Width))
                l.Y = Math.Max(0, Math.Min(1, arrasteY0 + (pos.Y - arrasteInicio.Y) / area.Height))

            Case "canto"
                If l.Tipo = TipoForma.Texto Then
                    Dim c = Centro(l, area)
                    Dim dist = Math.Sqrt((pos.X - c.X) ^ 2 + (pos.Y - c.Y) ^ 2)
                    l.Altura = Math.Max(0.008, Math.Min(0.3, arrasteTamanho0 * dist / arrasteDistancia0))
                    Exit Select
                End If
                ' Redimensiona em torno do centro, nos eixos da própria forma
                Dim local = ParaLocal(Centro(l, area), l.Angulo, pos)
                Dim w = Math.Max(6, 2 * Math.Abs(local.X)), h = Math.Max(6, 2 * Math.Abs(local.Y))
                If shift Then
                    w = Math.Max(w, h) : h = w
                End If
                l.Comprimento = w / area.Width
                l.Altura = h / area.Width

            Case "giro"
                ' A ponta fica acima da forma: o ângulo do mouse em volta do centro, mais 90°
                Dim c = Centro(l, area)
                Dim ang = Math.Atan2(pos.Y - c.Y, pos.X - c.X) * 180 / Math.PI + 90
                If shift Then ang = Math.Round(ang / 15) * 15
                l.Angulo = NormalizarAngulo(ang)

            Case Else
                ' Linha/seta: a outra ponta fica parada; a linha passa a ir dela até o mouse
                Dim p = PontasLinha(l, area)
                Dim arrastandoInicio = (arrasteLinha = "p1")
                Dim fixa = If(arrastandoInicio, p(1), p(0))
                Dim inicio = If(arrastandoInicio, pos, fixa)
                Dim fim = If(arrastandoInicio, fixa, pos)
                Dim compr = Math.Max(4, Math.Sqrt((fim.X - inicio.X) ^ 2 + (fim.Y - inicio.Y) ^ 2))
                Dim ang = Math.Atan2(fim.Y - inicio.Y, fim.X - inicio.X) * 180 / Math.PI
                If shift Then ang = Math.Round(ang / 15) * 15
                Dim a = ang * Math.PI / 180
                Dim meioX = Math.Cos(a) * compr / 2, meioY = Math.Sin(a) * compr / 2
                Dim cx = If(arrastandoInicio, fixa.X - meioX, fixa.X + meioX)
                Dim cy = If(arrastandoInicio, fixa.Y - meioY, fixa.Y + meioY)
                l.Angulo = NormalizarAngulo(ang)
                l.Comprimento = compr / area.Width
                l.X = (cx - area.X) / area.Width
                l.Y = (cy - area.Y) / area.Height
        End Select

        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub CnvLinhas_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs)
        If arrasteLinha = "" Then Return
        arrasteLinha = ""
        cnvLinhas.ReleaseMouseCapture()
        e.Handled = True
    End Sub

    Private Shared Function NormalizarAngulo(graus As Double) As Double
        Dim g = graus Mod 360
        If g > 180 Then g -= 360
        If g <= -180 Then g += 360
        Return g
    End Function

    ' Delete com o modo ligado apaga a forma selecionada
    Private Function TratarTeclaLinhas(e As KeyEventArgs) As Boolean
        If criandoLinhaTipo.HasValue AndAlso e.Key = Key.Escape Then
            CancelarCriacaoLinha()
            Return True
        End If
        If Not modoLinhas OrElse linhaSelecionada Is Nothing Then Return False
        If e.Key <> Key.Delete Then Return False
        If TypeOf Keyboard.FocusedElement Is TextBox Then Return False
        Return ExcluirLinhaSelecionada()
    End Function
End Class
