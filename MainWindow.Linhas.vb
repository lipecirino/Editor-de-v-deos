Imports System.Windows.Media.Imaging

' --- LINHAS DE REFERÊNCIA ---
' Desenhadas sobre o vídeo, por vídeo, só na tela: não entram na exportação e somem ao fechar o programa.
' Com o botão de linhas ligado: clique seleciona, arrastar a linha move, arrastar uma ponta gira e estica
' (Shift prende a rotação de 15 em 15°), e o painel ajusta cor, espessura, comprimento e rotação.
Partial Class MainWindow

    Private Shared ReadOnly CoresLinha As Color() = {
        Color.FromRgb(&HFF, &H3B, &H30),   ' vermelho
        Color.FromRgb(&HFF, &HCC, &H0),    ' amarelo
        Color.FromRgb(&H34, &HC7, &H59),   ' verde
        Color.FromRgb(&H32, &HAD, &HE6),   ' azul-claro
        Color.FromRgb(&HFF, &H2D, &H92),   ' rosa
        Colors.White,
        Colors.Black}

    Private modoLinhas As Boolean = False
    Private linhaSelecionada As LinhaReferencia = Nothing
    Private arrasteLinha As String = ""            ' "corpo", "p1" ou "p2"
    Private arrasteInicio As Point
    Private arrasteX0 As Double, arrasteY0 As Double
    Private atualizandoPainelLinhas As Boolean = False
    Private ultimaCorLinha As Color = CoresLinha(0)
    Private ultimaEspessuraLinha As Double = 3

    Private Function LinhasDoVideo() As List(Of LinhaReferencia)
        Return If(videoAtual IsNot Nothing, videoAtual.LinhasReferencia, Nothing)
    End Function

    ' Retângulo ocupado pela imagem do vídeo dentro da camada (Stretch=Uniform, centralizado)
    Private Function AreaVideoLinhas() As Rect
        Dim cw = cnvLinhas.ActualWidth, ch = cnvLinhas.ActualHeight
        If cw <= 0 OrElse ch <= 0 Then Return Rect.Empty
        Dim vw As Double = VisualizadorVideo.NaturalVideoWidth, vh As Double = VisualizadorVideo.NaturalVideoHeight
        If vw <= 0 OrElse vh <= 0 Then
            Dim src = TryCast(imgFrameBuffer.Source, BitmapSource)
            If src IsNot Nothing Then vw = src.PixelWidth : vh = src.PixelHeight
        End If
        If vw <= 0 OrElse vh <= 0 Then Return New Rect(0, 0, cw, ch)
        Dim s = Math.Min(cw / vw, ch / vh)
        Dim w = vw * s, h = vh * s
        Return New Rect((cw - w) / 2, (ch - h) / 2, w, h)
    End Function

    ' Pontas da linha em pixels da camada: (0) início, (1) fim no sentido do ângulo
    Private Shared Function PontasLinha(l As LinhaReferencia, area As Rect) As Point()
        Dim cx = area.X + l.X * area.Width, cy = area.Y + l.Y * area.Height
        Dim meio = l.Comprimento * area.Width / 2
        Dim a = l.Angulo * Math.PI / 180
        Dim dx = Math.Cos(a) * meio, dy = Math.Sin(a) * meio
        Return {New Point(cx - dx, cy - dy), New Point(cx + dx, cy + dy)}
    End Function

    Private Shared Function NovaLinhaShape(p As Point(), pincel As Brush, espessura As Double) As Shapes.Line
        Return New Shapes.Line() With {
            .X1 = p(0).X, .Y1 = p(0).Y, .X2 = p(1).X, .Y2 = p(1).Y,
            .Stroke = pincel, .StrokeThickness = espessura,
            .StrokeStartLineCap = PenLineCap.Round, .StrokeEndLineCap = PenLineCap.Round,
            .IsHitTestVisible = False}
    End Function

    Private Sub DesenharLinhasReferencia()
        If cnvLinhas Is Nothing Then Return
        cnvLinhas.Children.Clear()
        ' Fora do modo de edição a camada não pega cliques (o clique no vídeo continua dando play/pausa)
        cnvLinhas.IsHitTestVisible = modoLinhas
        cnvLinhas.Background = If(modoLinhas, Brushes.Transparent, Nothing)

        Dim lista = LinhasDoVideo()
        If lista Is Nothing OrElse lista.Count = 0 Then Return
        Dim area = AreaVideoLinhas()
        If area.IsEmpty Then Return

        For Each l In lista
            If Not l.Visivel Then Continue For
            Dim p = PontasLinha(l, area)
            Dim selecionada = modoLinhas AndAlso l Is linhaSelecionada

            If selecionada Then
                ' Contorno claro tracejado em volta da linha selecionada
                Dim realce = NovaLinhaShape(p, Brushes.White, l.Espessura + 6)
                realce.Opacity = 0.45
                realce.StrokeDashArray = New DoubleCollection({1, 1})
                cnvLinhas.Children.Add(realce)
            End If

            cnvLinhas.Children.Add(NovaLinhaShape(p, Paleta.Pincel(l.Cor), l.Espessura))

            If modoLinhas Then
                ' Área de clique mais larga que o traço, para linhas finas serem fáceis de pegar
                Dim alvo = NovaLinhaShape(p, Brushes.Transparent, Math.Max(16, l.Espessura + 12))
                alvo.IsHitTestVisible = True
                alvo.Cursor = Cursors.SizeAll
                alvo.Tag = l
                alvo.ToolTip = "Arraste para mover"
                AddHandler alvo.MouseLeftButtonDown, AddressOf LinhaCorpo_MouseLeftButtonDown
                cnvLinhas.Children.Add(alvo)
            End If

            If selecionada Then
                For i = 0 To 1
                    Dim ponta As New Shapes.Ellipse() With {
                        .Width = 14, .Height = 14, .Fill = Brushes.White,
                        .Stroke = Paleta.Pincel(l.Cor), .StrokeThickness = 3,
                        .Cursor = Cursors.Cross, .Tag = If(i = 0, "p1", "p2"),
                        .ToolTip = "Arraste para girar e esticar (Shift: de 15 em 15°)"}
                    Canvas.SetLeft(ponta, p(i).X - 7)
                    Canvas.SetTop(ponta, p(i).Y - 7)
                    AddHandler ponta.MouseLeftButtonDown, AddressOf LinhaPonta_MouseLeftButtonDown
                    cnvLinhas.Children.Add(ponta)
                Next
            End If
        Next
    End Sub

    ' --- Painel ---

    Private Sub MontarCoresLinha()
        wrapCoresLinha.Children.Clear()
        For Each c In CoresLinha
            Dim amostra As New Border() With {
                .Width = 20, .Height = 20, .CornerRadius = New CornerRadius(10), .Margin = New Thickness(0, 0, 6, 0),
                .Background = Paleta.Pincel(c), .BorderBrush = Brushes.White, .BorderThickness = New Thickness(1),
                .Cursor = Cursors.Hand, .Tag = c}
            AddHandler amostra.MouseLeftButtonDown, AddressOf CorLinha_MouseLeftButtonDown
            wrapCoresLinha.Children.Add(amostra)
        Next
    End Sub

    Private Sub AtualizarPainelLinhas()
        If pnlLinhas Is Nothing Then Return
        atualizandoPainelLinhas = True
        Dim lista = LinhasDoVideo()
        Dim qtd = If(lista Is Nothing, 0, lista.Count)
        Dim l = linhaSelecionada

        btnAdicionarLinha.IsEnabled = videoAtual IsNot Nothing
        btnExcluirLinha.IsEnabled = l IsNot Nothing
        pnlLinhaProps.IsEnabled = l IsNot Nothing
        pnlLinhaProps.Opacity = If(l IsNot Nothing, 1, 0.45)

        If qtd = 0 Then
            lblLinhasDica.Text = "Nenhuma linha neste vídeo. Clique em Nova para adicionar."
        ElseIf l Is Nothing Then
            lblLinhasDica.Text = If(qtd = 1, "1 linha neste vídeo.", $"{qtd} linhas neste vídeo.") & " Clique numa linha para editar."
        Else
            lblLinhasDica.Text = "Arraste a linha para mover e as pontas para girar e esticar."
        End If

        If l IsNot Nothing Then
            sldLinhaEspessura.Value = l.Espessura
            sldLinhaComprimento.Value = Math.Max(sldLinhaComprimento.Minimum, Math.Min(sldLinhaComprimento.Maximum, l.Comprimento * 100))
            sldLinhaRotacao.Value = l.Angulo
            For Each amostra As Border In wrapCoresLinha.Children
                Dim igual = DirectCast(amostra.Tag, Color) = l.Cor
                amostra.BorderThickness = New Thickness(If(igual, 3, 1))
            Next
        End If
        AtualizarTextosLinha()
        MontarListaLinhas()
        atualizandoPainelLinhas = False
    End Sub

    ' Lista das linhas do vídeo: bolinha da cor, nome, ângulo/comprimento, olho (ocultar) e lixeira
    Private Sub MontarListaLinhas()
        pnlListaLinhas.Children.Clear()
        Dim lista = LinhasDoVideo()
        If lista Is Nothing OrElse lista.Count = 0 Then
            svListaLinhas.Visibility = Visibility.Collapsed
            Return
        End If
        svListaLinhas.Visibility = Visibility.Visible

        Dim estiloBotao = DirectCast(FindResource("BotaoListaLinha"), Style)
        For i = 0 To lista.Count - 1
            Dim l = lista(i)
            Dim selecionada = l Is linhaSelecionada
            Dim opaco = If(l.Visivel, 1.0, 0.45)

            Dim grade As New Grid()
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = New GridLength(1, GridUnitType.Star)})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})
            grade.ColumnDefinitions.Add(New ColumnDefinition() With {.Width = GridLength.Auto})

            Dim bolinha As New Border() With {
                .Width = 10, .Height = 10, .CornerRadius = New CornerRadius(5), .Margin = New Thickness(0, 0, 8, 0),
                .Background = Paleta.Pincel(l.Cor), .BorderBrush = Brushes.White, .BorderThickness = New Thickness(0.5),
                .VerticalAlignment = VerticalAlignment.Center, .Opacity = opaco}
            grade.Children.Add(bolinha)

            Dim nome As New TextBlock() With {
                .Text = $"Linha {i + 1}", .Foreground = Brushes.White, .FontSize = 11.5, .Opacity = opaco,
                .FontWeight = If(selecionada, FontWeights.SemiBold, FontWeights.Normal), .VerticalAlignment = VerticalAlignment.Center}
            Grid.SetColumn(nome, 1)
            grade.Children.Add(nome)

            Dim info As New TextBlock() With {
                .Text = $"{l.Angulo:0}° · {l.Comprimento * 100:0}%", .Foreground = New SolidColorBrush(Color.FromArgb(&HB3, 255, 255, 255)),
                .FontSize = 10.5, .Margin = New Thickness(6, 0, 4, 0), .VerticalAlignment = VerticalAlignment.Center, .Opacity = opaco}
            Grid.SetColumn(info, 2)
            grade.Children.Add(info)

            Dim btnOlho As New Button() With {
                .Style = estiloBotao, .Tag = l,
                .Content = If(l.Visivel, ChrW(&HE7B3).ToString(), ChrW(&HED1A).ToString()),
                .ToolTip = If(l.Visivel, "Ocultar esta linha", "Mostrar esta linha")}
            AddHandler btnOlho.Click, AddressOf BtnOlhoLinha_Click
            Grid.SetColumn(btnOlho, 3)
            grade.Children.Add(btnOlho)

            Dim btnLixo As New Button() With {
                .Style = estiloBotao, .Tag = l, .Content = ChrW(&HE74D).ToString(),
                .Foreground = New SolidColorBrush(Color.FromRgb(&HFF, &H6B, &H61)), .ToolTip = "Excluir esta linha"}
            AddHandler btnLixo.Click, AddressOf BtnLixoLinha_Click
            Grid.SetColumn(btnLixo, 4)
            grade.Children.Add(btnLixo)

            Dim linhaLista As New Border() With {
                .Child = grade, .Padding = New Thickness(6, 3, 2, 3), .CornerRadius = New CornerRadius(6),
                .Margin = New Thickness(0, 0, 0, 2), .Cursor = Cursors.Hand, .Tag = l,
                .Background = If(selecionada, New SolidColorBrush(Color.FromArgb(&H40, 255, 255, 255)), Brushes.Transparent),
                .ToolTip = "Clique para selecionar"}
            AddHandler linhaLista.MouseLeftButtonDown, AddressOf ItemListaLinha_MouseLeftButtonDown
            pnlListaLinhas.Children.Add(linhaLista)
        Next
    End Sub

    ' Clique num item da lista: seleciona a linha (uma linha oculta volta a aparecer)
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
        ' Linha oculta não fica selecionada (não dá para arrastar o que não aparece)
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

    Private Sub AtualizarTextosLinha()
        Dim l = linhaSelecionada
        lblLinhaEspessura.Text = If(l Is Nothing, "", $"{l.Espessura:0} px")
        lblLinhaComprimento.Text = If(l Is Nothing, "", $"{l.Comprimento * 100:0}%")
        lblLinhaRotacao.Text = If(l Is Nothing, "", $"{l.Angulo:0}°")
    End Sub

    Private Sub BtnLinhas_Checked(sender As Object, e As RoutedEventArgs)
        modoLinhas = True
        pnlLinhas.Visibility = Visibility.Visible
        If wrapCoresLinha.Children.Count = 0 Then MontarCoresLinha()
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub BtnLinhas_Unchecked(sender As Object, e As RoutedEventArgs)
        modoLinhas = False
        linhaSelecionada = Nothing
        arrasteLinha = ""
        pnlLinhas.Visibility = Visibility.Collapsed
        DesenharLinhasReferencia()
    End Sub

    ' Troca de vídeo: cada vídeo tem as próprias linhas
    Private Sub AtualizarLinhasDoVideo()
        If btnLinhas Is Nothing Then Return
        linhaSelecionada = Nothing
        arrasteLinha = ""
        btnLinhas.IsEnabled = videoAtual IsNot Nothing
        If videoAtual Is Nothing Then btnLinhas.IsChecked = False
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

    Private Sub BtnAdicionarLinha_Click(sender As Object, e As RoutedEventArgs)
        Dim lista = LinhasDoVideo()
        If lista Is Nothing Then Return
        ' Cada nova linha um pouco abaixo da anterior, para não ficarem empilhadas
        Dim nova As New LinhaReferencia() With {
            .Y = 0.3 + 0.1 * (lista.Count Mod 5),
            .Cor = ultimaCorLinha, .Espessura = ultimaEspessuraLinha}
        lista.Add(nova)
        linhaSelecionada = nova
        DesenharLinhasReferencia()
        AtualizarPainelLinhas()
    End Sub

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
        ElseIf sender Is sldLinhaComprimento Then
            linhaSelecionada.Comprimento = sldLinhaComprimento.Value / 100.0
        ElseIf sender Is sldLinhaRotacao Then
            linhaSelecionada.Angulo = Math.Round(sldLinhaRotacao.Value)
        End If
        DesenharLinhasReferencia()
        AtualizarTextosLinha()
    End Sub

    ' Cliques no painel não chegam ao vídeo (que alternaria play/pausa)
    Private Sub PnlLinhas_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
    End Sub

    ' --- Mouse na camada ---

    Private Sub CnvLinhas_SizeChanged(sender As Object, e As SizeChangedEventArgs)
        DesenharLinhasReferencia()
    End Sub

    ' Clique fora das linhas: tira a seleção (e não dá play/pausa)
    Private Sub CnvLinhas_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs)
        e.Handled = True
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
        cnvLinhas.CaptureMouse()
    End Sub

    Private Sub CnvLinhas_MouseMove(sender As Object, e As MouseEventArgs)
        If arrasteLinha = "" OrElse linhaSelecionada Is Nothing OrElse e.LeftButton <> MouseButtonState.Pressed Then Return
        Dim area = AreaVideoLinhas()
        If area.IsEmpty OrElse area.Width <= 0 OrElse area.Height <= 0 Then Return
        Dim l = linhaSelecionada
        Dim pos = e.GetPosition(cnvLinhas)

        If arrasteLinha = "corpo" Then
            l.X = Math.Max(0, Math.Min(1, arrasteX0 + (pos.X - arrasteInicio.X) / area.Width))
            l.Y = Math.Max(0, Math.Min(1, arrasteY0 + (pos.Y - arrasteInicio.Y) / area.Height))
        Else
            ' A outra ponta fica parada; a linha passa a ir dela até o mouse
            Dim p = PontasLinha(l, area)
            Dim arrastandoInicio = (arrasteLinha = "p1")
            Dim fixa = If(arrastandoInicio, p(1), p(0))
            Dim inicio = If(arrastandoInicio, pos, fixa)
            Dim fim = If(arrastandoInicio, fixa, pos)
            Dim compr = Math.Max(4, Math.Sqrt((fim.X - inicio.X) ^ 2 + (fim.Y - inicio.Y) ^ 2))
            Dim ang = Math.Atan2(fim.Y - inicio.Y, fim.X - inicio.X) * 180 / Math.PI
            If Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) Then ang = Math.Round(ang / 15) * 15
            Dim a = ang * Math.PI / 180
            Dim meioX = Math.Cos(a) * compr / 2, meioY = Math.Sin(a) * compr / 2
            Dim cx = If(arrastandoInicio, fixa.X - meioX, fixa.X + meioX)
            Dim cy = If(arrastandoInicio, fixa.Y - meioY, fixa.Y + meioY)
            l.Angulo = NormalizarAngulo(ang)
            l.Comprimento = compr / area.Width
            l.X = (cx - area.X) / area.Width
            l.Y = (cy - area.Y) / area.Height
        End If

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

    ' Delete com o modo de linhas ligado apaga a linha selecionada
    Private Function TratarTeclaLinhas(e As KeyEventArgs) As Boolean
        If Not modoLinhas OrElse linhaSelecionada Is Nothing Then Return False
        If e.Key <> Key.Delete Then Return False
        If TypeOf Keyboard.FocusedElement Is TextBox Then Return False
        Return ExcluirLinhaSelecionada()
    End Function
End Class
