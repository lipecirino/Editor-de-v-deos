' --- MEDIDAS EM ESCALA REAL ---
' Uma linha de "Escala" recebe a medida real (ex.: 250 mm); as linhas de "Medir" mostram o valor na mesma escala.
' Só na tela, por vídeo: não entram na exportação e somem ao fechar o programa (como as linhas de referência).
' Com o botão ligado: clique seleciona, arrastar move, as pontas esticam (Shift prende o ângulo de 15 em 15°).
Partial Class MainWindow

    Private Shared ReadOnly CorEscala As Color = Color.FromRgb(&HFF, &HCC, &H0)
    Private Shared ReadOnly CorMedida As Color = Color.FromRgb(&H32, &HAD, &HE6)
    Private Shared ReadOnly CorAngulo As Color = Color.FromRgb(&H34, &HC7, &H59)

    Private Shared Function CorDoTipo(t As TipoMedida) As Color
        Select Case t
            Case TipoMedida.Escala : Return CorEscala
            Case TipoMedida.Angulo : Return CorAngulo
            Case Else : Return CorMedida
        End Select
    End Function

    Private modoMedidas As Boolean = False
    Private medidaSelecionada As MedidaReferencia = Nothing
    Private arrasteMedida As String = ""             ' "corpo", "p1", "p2"
    Private arrasteMedidaInicio As Point
    Private arrasteMedidaOrig As MedidaReferencia    ' cópia dos pontos no início do arraste
    Private atualizandoPainelMedidas As Boolean = False

    ' Criação por dois cliques: o 1º define o começo e o 2º o fim (pontos em frações do vídeo)
    Private criandoTipo As TipoMedida? = Nothing
    Private criandoP1 As Point? = Nothing
    Private criandoP2 As Point? = Nothing            ' só ângulo: o vértice
    Private criandoMouse As Point? = Nothing

    Private Function MedidasDoVideo() As List(Of MedidaReferencia)
        Return If(videoAtual IsNot Nothing, videoAtual.Medidas, Nothing)
    End Function

    Private Function EscalaDoVideo() As MedidaReferencia
        Dim lista = MedidasDoVideo()
        If lista Is Nothing Then Return Nothing
        Return lista.FirstOrDefault(Function(m) m.Tipo = TipoMedida.Escala)
    End Function

    Private Shared Function FormatarValor(v As Double) As String
        Return Math.Round(v, If(Math.Abs(v) >= 100, 1, 2)).ToString("0.##")
    End Function

    ' Texto mostrado no vídeo e na lista: a escala mostra o valor real; a medida, o valor na escala
    Private Function TextoMedida(m As MedidaReferencia) As String
        If m.Tipo = TipoMedida.Angulo Then
            Dim areaA = AreaVideoLinhas()
            If areaA.IsEmpty Then Return ""
            Return $"{FormatarValor(AnguloGraus(m, areaA))}°"
        End If
        Dim escala = EscalaDoVideo()
        If m.Tipo = TipoMedida.Escala Then
            Return If(m.Valor > 0, $"Escala: {FormatarValor(m.Valor)} {m.Unidade}", "Informe a medida real")
        End If
        Dim area = AreaVideoLinhas()
        If escala Is Nothing OrElse escala.Valor <= 0 OrElse area.IsEmpty Then Return "sem escala"
        Dim aspecto = area.Height / area.Width
        Dim referencia = escala.ComprimentoRelativo(aspecto)
        If referencia < 0.000001 Then Return "sem escala"
        Return $"{FormatarValor(m.ComprimentoRelativo(aspecto) / referencia * escala.Valor)} {escala.Unidade}"
    End Function

    ' Ângulo (0 a 180°) no vértice (2º ponto), medido em pixels da imagem exibida
    Private Shared Function AnguloGraus(m As MedidaReferencia, area As Rect) As Double
        Dim ax = (m.X1 - m.X2) * area.Width, ay = (m.Y1 - m.Y2) * area.Height
        Dim bx = (m.X3 - m.X2) * area.Width, by = (m.Y3 - m.Y2) * area.Height
        Dim d = Math.Atan2(by, bx) - Math.Atan2(ay, ax)
        d = Math.Abs(Math.Atan2(Math.Sin(d), Math.Cos(d)))
        Return d * 180 / Math.PI
    End Function

    Private Sub DesenharAngulo(m As MedidaReferencia, area As Rect, selecionada As Boolean, cor As Color)
        Dim pincel = Paleta.Pincel(cor)
        Dim p1 = PontoMedida(area, m.X1, m.Y1), v = PontoMedida(area, m.X2, m.Y2), p3 = PontoMedida(area, m.X3, m.Y3)
        If selecionada Then
            For Each par In {(p1, v), (v, p3)}
                Dim realce = NovaLinhaShape(par.Item1, par.Item2, Brushes.White, 9)
                realce.Opacity = 0.45
                realce.StrokeDashArray = New DoubleCollection({1, 1})
                cnvMedidas.Children.Add(realce)
            Next
        End If
        For Each par In {(p1, v), (v, p3)}
            Dim sombra = NovaLinhaShape(par.Item1, par.Item2, Brushes.Black, 5)
            sombra.Opacity = 0.45
            cnvMedidas.Children.Add(sombra)
            cnvMedidas.Children.Add(NovaLinhaShape(par.Item1, par.Item2, pincel, 2.5))
        Next

        ' Arco no vértice
        Dim a1 = Math.Atan2(p1.Y - v.Y, p1.X - v.X), a2 = Math.Atan2(p3.Y - v.Y, p3.X - v.X)
        Dim d = Math.Atan2(Math.Sin(a2 - a1), Math.Cos(a2 - a1))
        Dim l1 = Math.Sqrt((p1.X - v.X) ^ 2 + (p1.Y - v.Y) ^ 2), l3 = Math.Sqrt((p3.X - v.X) ^ 2 + (p3.Y - v.Y) ^ 2)
        Dim raio = Math.Min(30.0, 0.5 * Math.Min(l1, l3))
        If raio > 4 Then
            Dim pts As New PointCollection()
            For i = 0 To 24
                Dim a = a1 + d * i / 24
                pts.Add(New Point(v.X + Math.Cos(a) * raio, v.Y + Math.Sin(a) * raio))
            Next
            cnvMedidas.Children.Add(New Shapes.Polyline() With {
                .Points = pts, .Stroke = pincel, .StrokeThickness = 2, .IsHitTestVisible = False})
        End If

        ' Valor na direção da bissetriz
        Dim texto As New TextBlock() With {
            .Text = TextoMedida(m), .FontSize = 12, .FontWeight = FontWeights.SemiBold,
            .Foreground = Brushes.White, .FontFamily = New FontFamily("Segoe UI")}
        Dim etiqueta As New Border() With {
            .Child = texto, .Background = Paleta.Pincel(Color.FromArgb(&HD0, &H1C, &H1C, &H1E)),
            .BorderBrush = pincel, .BorderThickness = New Thickness(1.5), .CornerRadius = New CornerRadius(7),
            .Padding = New Thickness(7, 2, 7, 3), .IsHitTestVisible = False}
        etiqueta.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
        Dim tam = etiqueta.DesiredSize
        Dim bis = a1 + d / 2
        Dim bx = Math.Cos(bis), by = Math.Sin(bis)
        Dim dist = Math.Max(raio, 14) + 12 + Math.Abs(bx) * tam.Width / 2 + Math.Abs(by) * tam.Height / 2
        Canvas.SetLeft(etiqueta, Math.Max(0, Math.Min(cnvMedidas.ActualWidth - tam.Width, v.X + bx * dist - tam.Width / 2)))
        Canvas.SetTop(etiqueta, Math.Max(0, Math.Min(cnvMedidas.ActualHeight - tam.Height, v.Y + by * dist - tam.Height / 2)))
        cnvMedidas.Children.Add(etiqueta)

        If modoMedidas AndAlso Not criandoTipo.HasValue Then
            For Each par In {(p1, v), (v, p3)}
                Dim alvo = NovaLinhaShape(par.Item1, par.Item2, Brushes.Transparent, 16)
                alvo.IsHitTestVisible = True
                alvo.Cursor = Cursors.SizeAll
                alvo.Tag = m
                alvo.ToolTip = "Arraste para mover"
                AddHandler alvo.MouseLeftButtonDown, AddressOf MedidaCorpo_MouseLeftButtonDown
                cnvMedidas.Children.Add(alvo)
            Next
        End If
        If selecionada Then
            cnvMedidas.Children.Add(NovaPontaMedida(p1, cor, "p1"))
            cnvMedidas.Children.Add(NovaPontaMedida(v, cor, "p2"))
            cnvMedidas.Children.Add(NovaPontaMedida(p3, cor, "p3"))
        End If
    End Sub

    Private Shared Function PontoMedida(area As Rect, x As Double, y As Double) As Point
        Return New Point(area.X + x * area.Width, area.Y + y * area.Height)
    End Function

    Private Function NovaPontaMedida(pos As Point, cor As Color, tipo As String) As Shapes.Ellipse
        Dim ponta As New Shapes.Ellipse() With {
            .Width = 14, .Height = 14, .Fill = Brushes.White,
            .Stroke = Paleta.Pincel(cor), .StrokeThickness = 3,
            .Cursor = Cursors.Cross, .Tag = tipo, .ToolTip = "Arraste para esticar (Shift: de 15 em 15°)"}
        Canvas.SetLeft(ponta, pos.X - 7)
        Canvas.SetTop(ponta, pos.Y - 7)
        AddHandler ponta.MouseLeftButtonDown, AddressOf MedidaPonta_MouseLeftButtonDown
        Return ponta
    End Function

    Private Sub DesenharMedidas()
        If cnvMedidas Is Nothing Then Return
        cnvMedidas.Children.Clear()
        ' Fora do modo de edição a camada não pega cliques (o clique no vídeo continua dando play/pausa)
        cnvMedidas.IsHitTestVisible = modoMedidas
        cnvMedidas.Background = If(modoMedidas, Brushes.Transparent, Nothing)

        Dim lista = MedidasDoVideo()
        If lista Is Nothing OrElse (lista.Count = 0 AndAlso Not criandoTipo.HasValue) Then Return
        Dim area = AreaVideoLinhas()
        If area.IsEmpty Then Return

        ' Criando: o primeiro ponto fica marcado e a linha acompanha o mouse até o 2º clique
        Dim previa As MedidaReferencia = Nothing
        Dim itens As New List(Of MedidaReferencia)(lista)
        If criandoTipo.HasValue AndAlso criandoP1.HasValue Then
            Dim cp = CorDoTipo(criandoTipo.Value)
            Dim marcados As New List(Of Point) From {criandoP1.Value}
            If criandoP2.HasValue Then marcados.Add(criandoP2.Value)
            For Each mp In marcados
                Dim ponto As New Shapes.Ellipse() With {
                    .Width = 12, .Height = 12, .Fill = Brushes.White, .Stroke = Paleta.Pincel(cp), .StrokeThickness = 3,
                    .IsHitTestVisible = False}
                Dim pp = PontoMedida(area, mp.X, mp.Y)
                Canvas.SetLeft(ponto, pp.X - 6)
                Canvas.SetTop(ponto, pp.Y - 6)
                cnvMedidas.Children.Add(ponto)
            Next
            If criandoMouse.HasValue Then
                If criandoTipo.Value = TipoMedida.Angulo Then
                    ' Ângulo: antes do vértice a prévia é só um segmento; depois, o ângulo inteiro
                    If criandoP2.HasValue Then
                        previa = New MedidaReferencia() With {
                            .Tipo = TipoMedida.Angulo, .X1 = criandoP1.Value.X, .Y1 = criandoP1.Value.Y,
                            .X2 = criandoP2.Value.X, .Y2 = criandoP2.Value.Y, .X3 = criandoMouse.Value.X, .Y3 = criandoMouse.Value.Y}
                    Else
                        previa = New MedidaReferencia() With {
                            .Tipo = TipoMedida.Medida, .X1 = criandoP1.Value.X, .Y1 = criandoP1.Value.Y,
                            .X2 = criandoMouse.Value.X, .Y2 = criandoMouse.Value.Y}
                    End If
                Else
                    previa = New MedidaReferencia() With {
                        .Tipo = criandoTipo.Value, .X1 = criandoP1.Value.X, .Y1 = criandoP1.Value.Y,
                        .X2 = criandoMouse.Value.X, .Y2 = criandoMouse.Value.Y}
                End If
                itens.Add(previa)
            End If
        End If

        For Each m In itens
            If Not m.Visivel Then Continue For
            Dim selecionada = modoMedidas AndAlso m Is medidaSelecionada
            Dim cor = CorDoTipo(If(m Is previa AndAlso criandoTipo.HasValue AndAlso m.Tipo = TipoMedida.Medida, criandoTipo.Value, m.Tipo))
            If m.Tipo = TipoMedida.Angulo Then
                DesenharAngulo(m, area, selecionada, cor)
                Continue For
            End If
            Dim pincel = Paleta.Pincel(cor)
            Dim p1 = PontoMedida(area, m.X1, m.Y1), p2 = PontoMedida(area, m.X2, m.Y2)

            Dim dx = p2.X - p1.X, dy = p2.Y - p1.Y
            Dim compr = Math.Sqrt(dx * dx + dy * dy)
            Dim ux = If(compr > 0.5, dx / compr, 1.0), uy = If(compr > 0.5, dy / compr, 0.0)
            Dim nx = -uy, ny = ux                          ' perpendicular à linha

            If selecionada Then
                Dim realce = NovaLinhaShape(p1, p2, Brushes.White, 9)
                realce.Opacity = 0.45
                realce.StrokeDashArray = New DoubleCollection({1, 1})
                cnvMedidas.Children.Add(realce)
            End If
            ' Sombra escura por baixo, para a linha aparecer sobre qualquer imagem
            Dim sombra = NovaLinhaShape(p1, p2, Brushes.Black, 5)
            sombra.Opacity = 0.45
            cnvMedidas.Children.Add(sombra)
            cnvMedidas.Children.Add(NovaLinhaShape(p1, p2, pincel, 2.5))
            ' Travessões nas pontas, como numa cota de desenho técnico
            For Each p In {p1, p2}
                Dim a = New Point(p.X - nx * 8, p.Y - ny * 8), b = New Point(p.X + nx * 8, p.Y + ny * 8)
                Dim sb = NovaLinhaShape(a, b, Brushes.Black, 4.5)
                sb.Opacity = 0.45
                cnvMedidas.Children.Add(sb)
                cnvMedidas.Children.Add(NovaLinhaShape(a, b, pincel, 2.5))
            Next

            ' Valor ao lado do meio da linha (do lado de cima)
            Dim texto As New TextBlock() With {
                .Text = TextoMedida(m), .FontSize = 12, .FontWeight = FontWeights.SemiBold,
                .Foreground = Brushes.White, .FontFamily = New FontFamily("Segoe UI")}
            Dim etiqueta As New Border() With {
                .Child = texto, .Background = Paleta.Pincel(Color.FromArgb(&HD0, &H1C, &H1C, &H1E)),
                .BorderBrush = pincel, .BorderThickness = New Thickness(1.5), .CornerRadius = New CornerRadius(7),
                .Padding = New Thickness(7, 2, 7, 3), .IsHitTestVisible = False}
            etiqueta.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
            Dim tam = etiqueta.DesiredSize
            If ny > 0 Then nx = -nx : ny = -ny             ' sempre para cima
            Dim dist = 12 + Math.Abs(ny) * tam.Height / 2 + Math.Abs(nx) * tam.Width / 2
            Dim cx = (p1.X + p2.X) / 2 + nx * dist, cy = (p1.Y + p2.Y) / 2 + ny * dist
            Canvas.SetLeft(etiqueta, Math.Max(0, Math.Min(cnvMedidas.ActualWidth - tam.Width, cx - tam.Width / 2)))
            Canvas.SetTop(etiqueta, Math.Max(0, Math.Min(cnvMedidas.ActualHeight - tam.Height, cy - tam.Height / 2)))
            cnvMedidas.Children.Add(etiqueta)

            If modoMedidas AndAlso Not criandoTipo.HasValue Then
                ' Área de clique mais larga que o traço, para ser fácil de pegar
                Dim alvo = NovaLinhaShape(p1, p2, Brushes.Transparent, 16)
                alvo.IsHitTestVisible = True
                alvo.Cursor = Cursors.SizeAll
                alvo.Tag = m
                alvo.ToolTip = "Arraste para mover"
                AddHandler alvo.MouseLeftButtonDown, AddressOf MedidaCorpo_MouseLeftButtonDown
                cnvMedidas.Children.Add(alvo)
            End If
            If selecionada Then
                cnvMedidas.Children.Add(NovaPontaMedida(p1, cor, "p1"))
                cnvMedidas.Children.Add(NovaPontaMedida(p2, cor, "p2"))
            End If
        Next
    End Sub

    ' --- Painel ---

    Private Sub AtualizarPainelMedidas()
        If pnlMedidas Is Nothing Then Return
        atualizandoPainelMedidas = True
        Dim lista = MedidasDoVideo()
        Dim qtd = If(lista Is Nothing, 0, lista.Count)
        Dim escala = EscalaDoVideo()

        pnlAdicionarMedida.IsEnabled = videoAtual IsNot Nothing
        btnExcluirMedida.IsEnabled = medidaSelecionada IsNot Nothing
        btnCopiarMedidas.IsEnabled = qtd > 0
        btnAddEscala.ToolTip = If(escala Is Nothing, "Linha de referência com medida real conhecida", "Selecionar a linha de escala")

        pnlEscalaValor.Visibility = If(escala Is Nothing, Visibility.Collapsed, Visibility.Visible)
        If escala IsNot Nothing Then
            ' Só reescreve o campo se mudou (não tira o cursor do lugar enquanto se digita)
            Dim atual As Double
            If Not (Double.TryParse(txtEscalaValor.Text.Replace(",", "."), Globalization.NumberStyles.Float,
                                    Globalization.CultureInfo.InvariantCulture, atual) AndAlso atual = escala.Valor) Then
                txtEscalaValor.Text = If(escala.Valor > 0, escala.Valor.ToString("0.##"), "")
            End If
            rbUnMm.IsChecked = (escala.Unidade = "mm")
            rbUnCm.IsChecked = (escala.Unidade = "cm")
            rbUnM.IsChecked = (escala.Unidade = "m")
            rbUnPol.IsChecked = (escala.Unidade = "pol")
        End If

        If criandoTipo.HasValue Then
            If criandoTipo.Value = TipoMedida.Angulo Then
                lblMedidasDica.Text = If(Not criandoP1.HasValue, "Clique no vídeo na ponta do 1º braço do ângulo (Esc cancela).",
                                         If(Not criandoP2.HasValue, "Clique no vértice (ponto do meio do ângulo).",
                                            "Clique na ponta do 2º braço (Shift prende de 15 em 15°; Esc cancela)."))
            Else
                Dim nomeLinha = If(criandoTipo.Value = TipoMedida.Escala, "da escala", "da medida")
                lblMedidasDica.Text = If(criandoP1.HasValue,
                    $"Clique no ponto final {nomeLinha} (Shift prende o ângulo; Esc cancela).",
                    $"Clique no vídeo no ponto inicial {nomeLinha} (Esc cancela).")
            End If
        ElseIf escala Is Nothing Then
            lblMedidasDica.Text = "1) Clique em Escala e marque no vídeo os dois pontos de algo de medida conhecida. 2) Informe o valor real. 3) Use Medir para o restante."
        ElseIf escala.Valor <= 0 Then
            lblMedidasDica.Text = "Informe a medida real do segmento de escala (amarelo)."
        ElseIf medidaSelecionada IsNot Nothing Then
            lblMedidasDica.Text = "Arraste para mover e as pontas para esticar."
        Else
            lblMedidasDica.Text = "Use Medir para tirar medidas na escala definida."
        End If
        MontarListaMedidas()
        atualizandoPainelMedidas = False
    End Sub

    ' Registro das medidas do vídeo: bolinha da cor, nome, valor, olho (ocultar) e lixeira
    Private Sub MontarListaMedidas()
        pnlListaMedidas.Children.Clear()
        Dim lista = MedidasDoVideo()
        If lista Is Nothing OrElse lista.Count = 0 Then
            svListaMedidas.Visibility = Visibility.Collapsed
            Return
        End If
        svListaMedidas.Visibility = Visibility.Visible

        Dim estiloBotao = DirectCast(FindResource("BotaoListaLinha"), Style)
        Dim numero As Integer = 0, numeroAng As Integer = 0
        For Each m In lista
            Dim selecionada = m Is medidaSelecionada
            Dim opaco = If(m.Visivel, 1.0, 0.45)
            Dim nomeTexto As String
            If m.Tipo = TipoMedida.Escala Then
                nomeTexto = "Escala"
            ElseIf m.Tipo = TipoMedida.Angulo Then
                numeroAng += 1
                nomeTexto = $"Ângulo {numeroAng}"
            Else
                numero += 1
                nomeTexto = $"Medida {numero}"
            End If

            Dim grade As New Grid()
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = New GridLength(1, GridUnitType.Star)})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})

            Dim bolinha As New Border() With {
                .Width = 10, .Height = 10, .CornerRadius = New CornerRadius(5), .Margin = New Thickness(0, 0, 8, 0),
                .Background = Paleta.Pincel(CorDoTipo(m.Tipo)),
                .VerticalAlignment = VerticalAlignment.Center, .Opacity = opaco}
            grade.Children.Add(bolinha)

            Dim nome As New TextBlock() With {
                .Text = nomeTexto, .FontSize = 11.5, .Opacity = opaco,
                .FontWeight = If(selecionada, FontWeights.SemiBold, FontWeights.Normal), .VerticalAlignment = VerticalAlignment.Center}
            nome.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto")
            Grid.SetColumn(nome, 1)
            grade.Children.Add(nome)

            Dim valor As New TextBlock() With {
                .Text = If(m.Tipo = TipoMedida.Escala AndAlso m.Valor > 0, $"{FormatarValor(m.Valor)} {m.Unidade}",
                           If(m.Tipo = TipoMedida.Escala, "—", TextoMedida(m))),
                .FontSize = 11.5, .FontWeight = FontWeights.SemiBold, .Margin = New Thickness(6, 0, 4, 0),
                .VerticalAlignment = VerticalAlignment.Center, .Opacity = opaco}
            valor.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto")
            Grid.SetColumn(valor, 2)
            grade.Children.Add(valor)

            Dim btnOlho As New Button() With {
                .Style = estiloBotao, .Tag = m,
                .Content = If(m.Visivel, ChrW(&HE7B3).ToString(), ChrW(&HED1A).ToString()),
                .ToolTip = If(m.Visivel, "Ocultar", "Mostrar")}
            AddHandler btnOlho.Click, AddressOf BtnOlhoMedida_Click
            Grid.SetColumn(btnOlho, 3)
            grade.Children.Add(btnOlho)

            Dim btnLixo As New Button() With {
                .Style = estiloBotao, .Tag = m, .Content = ChrW(&HE74D).ToString(), .ToolTip = "Excluir"}
            btnLixo.SetResourceReference(Control.ForegroundProperty, "CorVermelho")
            AddHandler btnLixo.Click, AddressOf BtnLixoMedida_Click
            Grid.SetColumn(btnLixo, 4)
            grade.Children.Add(btnLixo)

            Dim linhaLista As New Border() With {
                .Child = grade, .Padding = New Thickness(8, 3, 3, 3), .CornerRadius = New CornerRadius(8),
                .Margin = New Thickness(0, 0, 0, 2), .Cursor = Cursors.Hand, .Tag = m,
                .Background = Brushes.Transparent, .ToolTip = "Clique para selecionar"}
            If selecionada Then linhaLista.SetResourceReference(Border.BackgroundProperty, "CorFundoCinza")
            AddHandler linhaLista.MouseLeftButtonDown, AddressOf ItemListaMedida_MouseLeftButtonDown
            pnlListaMedidas.Children.Add(linhaLista)
        Next
    End Sub

    Private Sub ItemListaMedida_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        Dim m = TryCast(DirectCast(sender, FrameworkElement).Tag, MedidaReferencia)
        If m Is Nothing Then Return
        m.Visivel = True
        medidaSelecionada = If(medidaSelecionada Is m, Nothing, m)
        DesenharMedidas()
        AtualizarPainelMedidas()
    End Sub

    Private Sub BtnOlhoMedida_Click(sender As Object, e As RoutedEventArgs)
        Dim m = TryCast(DirectCast(sender, FrameworkElement).Tag, MedidaReferencia)
        If m Is Nothing Then Return
        m.Visivel = Not m.Visivel
        If Not m.Visivel AndAlso medidaSelecionada Is m Then medidaSelecionada = Nothing
        DesenharMedidas()
        AtualizarPainelMedidas()
    End Sub

    Private Sub BtnLixoMedida_Click(sender As Object, e As RoutedEventArgs)
        ExcluirMedida(TryCast(DirectCast(sender, FrameworkElement).Tag, MedidaReferencia))
    End Sub

    Private Sub BtnExcluirMedida_Click(sender As Object, e As RoutedEventArgs)
        ExcluirMedida(medidaSelecionada)
    End Sub

    Private Function ExcluirMedida(m As MedidaReferencia) As Boolean
        Dim lista = MedidasDoVideo()
        If m Is Nothing OrElse lista Is Nothing Then Return False
        lista.Remove(m)
        If medidaSelecionada Is m Then medidaSelecionada = Nothing
        arrasteMedida = ""
        DesenharMedidas()
        AtualizarPainelMedidas()
        Return True
    End Function

    Private Sub BtnMedidas_Checked(sender As Object, e As RoutedEventArgs)
        ' Os dois painéis ocupam o mesmo canto: só um modo de cada vez
        If btnLinhas.IsChecked = True Then btnLinhas.IsChecked = False
        modoMedidas = True
        pnlMedidas.Visibility = Visibility.Visible
        DesenharMedidas()
        AtualizarPainelMedidas()
    End Sub

    Private Sub BtnMedidas_Unchecked(sender As Object, e As RoutedEventArgs)
        modoMedidas = False
        CancelarCriacaoMedida()
        medidaSelecionada = Nothing
        arrasteMedida = ""
        pnlMedidas.Visibility = Visibility.Collapsed
        If txtEscalaValor.IsKeyboardFocusWithin Then Keyboard.ClearFocus()
        DesenharMedidas()
    End Sub

    ' Troca de vídeo: cada vídeo tem as próprias medidas
    Private Sub AtualizarMedidasDoVideo()
        If btnMedidas Is Nothing Then Return
        CancelarCriacaoMedida()
        medidaSelecionada = Nothing
        arrasteMedida = ""
        btnMedidas.IsEnabled = videoAtual IsNot Nothing
        If videoAtual Is Nothing Then btnMedidas.IsChecked = False
        DesenharMedidas()
        AtualizarPainelMedidas()
    End Sub

    Private Sub BtnAdicionarMedida_Click(sender As Object, e As RoutedEventArgs)
        Dim lista = MedidasDoVideo()
        If lista Is Nothing Then Return
        Dim tipo = If(sender Is btnAddEscala, TipoMedida.Escala, If(sender Is btnAddAngulo, TipoMedida.Angulo, TipoMedida.Medida))
        ' Clicar de novo no mesmo botão cancela a criação em andamento
        If criandoTipo.HasValue AndAlso criandoTipo.Value = tipo Then
            CancelarCriacaoMedida()
            Return
        End If
        If tipo = TipoMedida.Escala Then
            Dim existente = EscalaDoVideo()
            If existente IsNot Nothing Then
                ' Só existe uma escala por vídeo: o botão a seleciona
                CancelarCriacaoMedida()
                existente.Visivel = True
                medidaSelecionada = existente
                DesenharMedidas()
                AtualizarPainelMedidas()
                Return
            End If
        End If
        ' Começa a criar: o 1º clique no vídeo define o começo e o 2º o fim
        criandoTipo = tipo
        criandoP1 = Nothing
        criandoP2 = Nothing
        criandoMouse = Nothing
        medidaSelecionada = Nothing
        cnvMedidas.Cursor = Cursors.Cross
        DesenharMedidas()
        AtualizarPainelMedidas()
    End Sub

    Private Sub CancelarCriacaoMedida()
        If Not criandoTipo.HasValue Then Return
        criandoTipo = Nothing
        criandoP1 = Nothing
        criandoP2 = Nothing
        criandoMouse = Nothing
        If cnvMedidas IsNot Nothing Then cnvMedidas.ClearValue(FrameworkElement.CursorProperty)
        DesenharMedidas()
        AtualizarPainelMedidas()
    End Sub

    ' Ponto do clique em fração do vídeo (preso dentro dele); com Shift e o 1º ponto definido, prende o ângulo em 15°
    Private Function PontoDeCriacao(pos As Point, area As Rect) As Point
        If criandoP1.HasValue AndAlso Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) Then
            Dim refP = If(criandoP2.HasValue, criandoP2.Value, criandoP1.Value)   ' ângulo: o 3º ponto prende em relação ao vértice
            Dim ini = PontoMedida(area, refP.X, refP.Y)
            Dim vx = pos.X - ini.X, vy = pos.Y - ini.Y
            Dim compr = Math.Sqrt(vx * vx + vy * vy)
            Dim ang = Math.Round(Math.Atan2(vy, vx) / (Math.PI / 12)) * (Math.PI / 12)
            pos = New Point(ini.X + Math.Cos(ang) * compr, ini.Y + Math.Sin(ang) * compr)
        End If
        Return New Point(Math.Max(0, Math.Min(1, (pos.X - area.X) / area.Width)),
                         Math.Max(0, Math.Min(1, (pos.Y - area.Y) / area.Height)))
    End Function

    ' Clique na tela durante a criação: 1º define o começo; 2º define o fim e cria a linha
    Private Sub ClicarCriacaoMedida(pos As Point)
        Dim area = AreaVideoLinhas()
        Dim lista = MedidasDoVideo()
        If area.IsEmpty OrElse area.Width <= 0 OrElse area.Height <= 0 OrElse lista Is Nothing Then Return
        Dim p = PontoDeCriacao(pos, area)
        If Not criandoP1.HasValue Then
            criandoP1 = p
            criandoMouse = Nothing
            DesenharMedidas()
            AtualizarPainelMedidas()
            Return
        End If
        ' Dois cliques no mesmo lugar não formam uma linha: espera outro ponto
        Dim ultimo = If(criandoP2.HasValue, criandoP2.Value, criandoP1.Value)
        Dim a = PontoMedida(area, ultimo.X, ultimo.Y), b = PontoMedida(area, p.X, p.Y)
        If Math.Abs(a.X - b.X) < 4 AndAlso Math.Abs(a.Y - b.Y) < 4 Then Return

        ' Ângulo: o 2º clique é o vértice; só o 3º cria
        If criandoTipo.Value = TipoMedida.Angulo AndAlso Not criandoP2.HasValue Then
            criandoP2 = p
            criandoMouse = Nothing
            DesenharMedidas()
            AtualizarPainelMedidas()
            Return
        End If

        Dim nova As New MedidaReferencia() With {
            .Tipo = criandoTipo.Value, .X1 = criandoP1.Value.X, .Y1 = criandoP1.Value.Y, .X2 = p.X, .Y2 = p.Y}
        If nova.Tipo = TipoMedida.Angulo Then
            nova.X2 = criandoP2.Value.X : nova.Y2 = criandoP2.Value.Y
            nova.X3 = p.X : nova.Y3 = p.Y
        End If
        Dim escala = (nova.Tipo = TipoMedida.Escala)
        If escala Then lista.Insert(0, nova) Else lista.Add(nova)   ' a escala vai para o começo da lista
        criandoTipo = Nothing
        criandoP1 = Nothing
        criandoP2 = Nothing
        criandoMouse = Nothing
        cnvMedidas.ClearValue(FrameworkElement.CursorProperty)
        medidaSelecionada = nova
        DesenharMedidas()
        AtualizarPainelMedidas()
        If escala Then
            ' Escala nova: já deixa o campo da medida real pronto para digitar
            Dispatcher.BeginInvoke(Threading.DispatcherPriority.Input, Sub()
                                                                            txtEscalaValor.Focus()
                                                                            txtEscalaValor.SelectAll()
                                                                        End Sub)
        End If
    End Sub


    Private Sub TxtEscalaValor_TextChanged(sender As Object, e As TextChangedEventArgs)
        If atualizandoPainelMedidas Then Return
        Dim escala = EscalaDoVideo()
        If escala Is Nothing Then Return
        Dim v As Double
        If Double.TryParse(txtEscalaValor.Text.Trim().Replace(",", "."), Globalization.NumberStyles.Float,
                           Globalization.CultureInfo.InvariantCulture, v) AndAlso v > 0 Then
            escala.Valor = v
        Else
            escala.Valor = 0
        End If
        DesenharMedidas()
        MontarListaMedidas()
    End Sub

    Private Sub RbUnidadeMedida_Checked(sender As Object, e As RoutedEventArgs)
        If atualizandoPainelMedidas Then Return
        Dim escala = EscalaDoVideo()
        If escala Is Nothing Then Return
        escala.Unidade = If(sender Is rbUnCm, "cm", If(sender Is rbUnM, "m", If(sender Is rbUnPol, "pol", "mm")))
        DesenharMedidas()
        MontarListaMedidas()
    End Sub

    Private Sub BtnCopiarMedidas_Click(sender As Object, e As RoutedEventArgs)
        Dim lista = MedidasDoVideo()
        If lista Is Nothing OrElse lista.Count = 0 Then Return
        Dim sb As New Text.StringBuilder()
        sb.AppendLine("Medidas de " & IO.Path.GetFileName(videoAtual.Caminho))
        Dim numero As Integer = 0, numeroAng As Integer = 0
        For Each m In lista
            If m.Tipo = TipoMedida.Escala Then
                sb.AppendLine("Escala: " & TextoMedida(m).Replace("Escala: ", ""))
            ElseIf m.Tipo = TipoMedida.Angulo Then
                numeroAng += 1
                sb.AppendLine($"Ângulo {numeroAng}: {TextoMedida(m)}")
            Else
                numero += 1
                sb.AppendLine($"Medida {numero}: {TextoMedida(m)}")
            End If
        Next
        Try
            Clipboard.SetText(sb.ToString())
        Catch
            ' Área de transferência ocupada por outro programa: ignora
        End Try
    End Sub

    ' Com o cursor no campo da escala, as teclas são do campo (não viram atalhos do player)
    Private Function DigitandoValorMedida() As Boolean
        Return txtEscalaValor IsNot Nothing AndAlso txtEscalaValor.IsKeyboardFocusWithin
    End Function

    ' Delete com o modo ligado apaga a medida selecionada
    Private Function TratarTeclaMedidas(e As KeyEventArgs) As Boolean
        If criandoTipo.HasValue AndAlso e.Key = Key.Escape Then
            CancelarCriacaoMedida()
            Return True
        End If
        If Not modoMedidas OrElse medidaSelecionada Is Nothing OrElse e.Key <> Key.Delete Then Return False
        If TypeOf Keyboard.FocusedElement Is TextBox Then Return False
        Return ExcluirMedida(medidaSelecionada)
    End Function

    ' --- Mouse na camada ---

    Private Sub CnvMedidas_SizeChanged(sender As Object, e As SizeChangedEventArgs)
        DesenharMedidas()
    End Sub

    ' Clique fora das medidas: tira a seleção (e não dá play/pausa)
    Private Sub CnvMedidas_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        If DigitandoValorMedida() Then Keyboard.ClearFocus()
        If criandoTipo.HasValue Then
            ClicarCriacaoMedida(e.GetPosition(cnvMedidas))
            Return
        End If
        If medidaSelecionada IsNot Nothing Then
            medidaSelecionada = Nothing
            DesenharMedidas()
            AtualizarPainelMedidas()
        End If
    End Sub

    Private Sub MedidaCorpo_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        Dim m = TryCast(DirectCast(sender, FrameworkElement).Tag, MedidaReferencia)
        If m Is Nothing Then Return
        If DigitandoValorMedida() Then Keyboard.ClearFocus()
        medidaSelecionada = m
        arrasteMedida = "corpo"
        arrasteMedidaInicio = e.GetPosition(cnvMedidas)
        arrasteMedidaOrig = New MedidaReferencia() With {.X1 = m.X1, .Y1 = m.Y1, .X2 = m.X2, .Y2 = m.Y2, .X3 = m.X3, .Y3 = m.Y3}
        cnvMedidas.CaptureMouse()
        DesenharMedidas()
        AtualizarPainelMedidas()
    End Sub

    Private Sub MedidaPonta_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
        If medidaSelecionada Is Nothing Then Return
        arrasteMedida = CStr(DirectCast(sender, FrameworkElement).Tag)
        cnvMedidas.CaptureMouse()
    End Sub

    Private Sub CnvMedidas_MouseMove(sender As Object, e As MouseEventArgs)
        ' Criando: depois do 1º clique a linha acompanha o mouse
        If criandoTipo.HasValue Then
            Dim areaC = AreaVideoLinhas()
            If criandoP1.HasValue AndAlso Not areaC.IsEmpty AndAlso areaC.Width > 0 AndAlso areaC.Height > 0 Then
                criandoMouse = PontoDeCriacao(e.GetPosition(cnvMedidas), areaC)
                DesenharMedidas()
            End If
            Return
        End If
        If arrasteMedida = "" OrElse medidaSelecionada Is Nothing OrElse e.LeftButton <> MouseButtonState.Pressed Then Return
        Dim area = AreaVideoLinhas()
        If area.IsEmpty OrElse area.Width <= 0 OrElse area.Height <= 0 Then Return
        Dim m = medidaSelecionada
        Dim pos = e.GetPosition(cnvMedidas)

        If arrasteMedida = "corpo" Then
            Dim o = arrasteMedidaOrig
            ' Move os dois pontos juntos, sem deixar nenhum sair do vídeo
            Dim ang = (m.Tipo = TipoMedida.Angulo)
            Dim minX = If(ang, Math.Min(o.X3, Math.Min(o.X1, o.X2)), Math.Min(o.X1, o.X2))
            Dim maxX = If(ang, Math.Max(o.X3, Math.Max(o.X1, o.X2)), Math.Max(o.X1, o.X2))
            Dim minY = If(ang, Math.Min(o.Y3, Math.Min(o.Y1, o.Y2)), Math.Min(o.Y1, o.Y2))
            Dim maxY = If(ang, Math.Max(o.Y3, Math.Max(o.Y1, o.Y2)), Math.Max(o.Y1, o.Y2))
            Dim dx = (pos.X - arrasteMedidaInicio.X) / area.Width
            Dim dy = (pos.Y - arrasteMedidaInicio.Y) / area.Height
            dx = Math.Max(-minX, Math.Min(1 - maxX, dx))
            dy = Math.Max(-minY, Math.Min(1 - maxY, dy))
            m.X1 = o.X1 + dx : m.X2 = o.X2 + dx
            m.Y1 = o.Y1 + dy : m.Y2 = o.Y2 + dy
            If ang Then
                m.X3 = o.X3 + dx : m.Y3 = o.Y3 + dy
            End If
        ElseIf m.Tipo = TipoMedida.Angulo Then
            ' Ângulo: pontas dos braços prendem em 15° em relação ao vértice; o vértice é livre
            Dim ini = PontoMedida(area, m.X2, m.Y2)
            Dim vx = pos.X - ini.X, vy = pos.Y - ini.Y
            Dim nx As Double, ny As Double
            If arrasteMedida = "p2" Then
                nx = (pos.X - area.X) / area.Width : ny = (pos.Y - area.Y) / area.Height
            Else
                If Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) Then
                    Dim compr = Math.Sqrt(vx * vx + vy * vy)
                    Dim a = Math.Round(Math.Atan2(vy, vx) / (Math.PI / 12)) * (Math.PI / 12)
                    vx = Math.Cos(a) * compr : vy = Math.Sin(a) * compr
                End If
                nx = (ini.X + vx - area.X) / area.Width : ny = (ini.Y + vy - area.Y) / area.Height
            End If
            nx = Math.Max(0, Math.Min(1, nx)) : ny = Math.Max(0, Math.Min(1, ny))
            Select Case arrasteMedida
                Case "p1" : m.X1 = nx : m.Y1 = ny
                Case "p2" : m.X2 = nx : m.Y2 = ny
                Case Else : m.X3 = nx : m.Y3 = ny
            End Select
        Else
            ' Ponta: a outra fica parada; Shift prende o ângulo em múltiplos de 15°
            Dim arrastandoInicio = (arrasteMedida = "p1")
            Dim fixa = If(arrastandoInicio, PontoMedida(area, m.X2, m.Y2), PontoMedida(area, m.X1, m.Y1))
            Dim vx = pos.X - fixa.X, vy = pos.Y - fixa.Y
            If Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) Then
                Dim compr = Math.Sqrt(vx * vx + vy * vy)
                Dim ang = Math.Round(Math.Atan2(vy, vx) / (Math.PI / 12)) * (Math.PI / 12)
                vx = Math.Cos(ang) * compr : vy = Math.Sin(ang) * compr
            End If
            Dim fx = Math.Max(0, Math.Min(1, (fixa.X + vx - area.X) / area.Width))
            Dim fy = Math.Max(0, Math.Min(1, (fixa.Y + vy - area.Y) / area.Height))
            If arrastandoInicio Then
                m.X1 = fx : m.Y1 = fy
            Else
                m.X2 = fx : m.Y2 = fy
            End If
        End If

        DesenharMedidas()
        MontarListaMedidas()
    End Sub

    Private Sub CnvMedidas_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs)
        If arrasteMedida = "" Then Return
        arrasteMedida = ""
        cnvMedidas.ReleaseMouseCapture()
        e.Handled = True
        AtualizarPainelMedidas()
    End Sub
End Class
