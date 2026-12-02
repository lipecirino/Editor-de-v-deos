' --- ZOOM E PAN DA IMAGEM ---
' Só para imagens, só na tela. A roda do mouse dá zoom no ponto sob o cursor; o botão do meio (ou arrastar com o
' botão esquerdo fora dos modos de linhas/medidas) move a imagem. O zoom entra em AreaVideoLinhas, então linhas,
' formas, textos e medidas (guardados em frações da imagem) acompanham a imagem; a espessura dos traços não muda.
Partial Class MainWindow

    Private Const ZOOM_MAXIMO As Double = 32
    Private Const FATOR_ZOOM As Double = 1.2

    Private panImagemAtivo As Boolean = False
    Private panImagemInicio As Point
    Private panImagemX0 As Double, panImagemY0 As Double

    Private Function ImagemAberta() As Boolean
        Return videoAtual IsNot Nothing   ' vale para imagens e vídeos
    End Function

    ' Aplica zoom/pan na figura e atualiza o selo; chamado ao trocar de arquivo e a cada mudança
    Private Sub AplicarZoomImagem()
        If imgFrameBuffer Is Nothing Then Return
        If Not ImagemAberta() Then
            imgFrameBuffer.RenderTransform = Transform.Identity
            VisualizadorVideo.RenderTransform = Transform.Identity
            RenderOptions.SetBitmapScalingMode(imgFrameBuffer, BitmapScalingMode.Linear)
            bdrSeloZoom.Visibility = Visibility.Collapsed
            Return
        End If
        Dim z = videoAtual.ZoomImagem
        Dim area = AreaVideoLinhas()
        Dim grupo As New TransformGroup()
        grupo.Children.Add(New ScaleTransform(z, z))
        If Not area.IsEmpty AndAlso z > 0 Then
            grupo.Children.Add(New TranslateTransform(videoAtual.PanXImagem * area.Width / z, videoAtual.PanYImagem * area.Height / z))
        End If
        imgFrameBuffer.RenderTransformOrigin = New Point(0.5, 0.5)
        imgFrameBuffer.RenderTransform = grupo
        VisualizadorVideo.RenderTransformOrigin = New Point(0.5, 0.5)
        VisualizadorVideo.RenderTransform = grupo.Clone()
        ' Bem ampliada, mostra os pixels nítidos (útil para medir)
        Dim modo = If(z >= 4, BitmapScalingMode.NearestNeighbor, BitmapScalingMode.Linear)
        RenderOptions.SetBitmapScalingMode(imgFrameBuffer, modo)
        RenderOptions.SetBitmapScalingMode(VisualizadorVideo, modo)
        lblSeloZoom.Text = $"{z * 100:0}%"
        bdrSeloZoom.Visibility = If(z > 1.0001, Visibility.Visible, Visibility.Collapsed)
    End Sub

    Private Sub RedesenharImagemZoom()
        AplicarZoomImagem()
        DesenharLinhasReferencia()
        DesenharMedidas()
    End Sub

    ' Tamanho da imagem ajustada à tela (sem zoom)
    Private Function TamanhoBaseImagem(area As Rect) As Size
        Dim z = Math.Max(1, videoAtual.ZoomImagem)
        Return New Size(area.Width / z, area.Height / z)
    End Function

    Private Sub LimitarPanImagem()
        Dim limite = videoAtual.ZoomImagem / 2
        If videoAtual.ZoomImagem <= 1.0001 Then limite = 0
        videoAtual.PanXImagem = Math.Max(-limite, Math.Min(limite, videoAtual.PanXImagem))
        videoAtual.PanYImagem = Math.Max(-limite, Math.Min(limite, videoAtual.PanYImagem))
    End Sub

    ' O evento veio de um painel/botão por cima do vídeo (que não deve dar zoom nem mover a imagem)?
    Private Function EmControleSobreVideo(origem As DependencyObject) As Boolean
        Dim o = origem
        While o IsNot Nothing AndAlso o IsNot bdrVideo
            If o Is pnlLinhas OrElse o Is pnlMedidas OrElse o Is bdrSeloRotacao OrElse o Is bdrSeloZoom OrElse o Is btnVideoAmpliado Then Return True
            Dim pai As DependencyObject = Nothing
            If TypeOf o Is Visual OrElse TypeOf o Is Media3D.Visual3D Then pai = VisualTreeHelper.GetParent(o)
            o = If(pai, LogicalTreeHelper.GetParent(o))
        End While
        Return False
    End Function

    Private Sub BdrVideo_PreviewMouseWheel(sender As Object, e As MouseWheelEventArgs)
        If Not ImagemAberta() OrElse EmControleSobreVideo(TryCast(e.OriginalSource, DependencyObject)) Then Return
        e.Handled = True
        Dim area = AreaVideoLinhas()
        If area.IsEmpty OrElse area.Width <= 0 OrElse area.Height <= 0 Then Return

        Dim z0 = videoAtual.ZoomImagem
        Dim z1 = Math.Max(1, Math.Min(ZOOM_MAXIMO, z0 * If(e.Delta > 0, FATOR_ZOOM, 1 / FATOR_ZOOM)))
        If Math.Abs(z1 - z0) < 0.000001 Then Return

        ' O ponto da imagem sob o cursor continua sob o cursor depois do zoom
        Dim p = e.GetPosition(cnvLinhas)
        Dim fx = (p.X - area.X) / area.Width, fy = (p.Y - area.Y) / area.Height
        Dim b = TamanhoBaseImagem(area)
        Dim w1 = b.Width * z1, h1 = b.Height * z1
        Dim cx = p.X - fx * w1 + w1 / 2, cy = p.Y - fy * h1 + h1 / 2
        videoAtual.ZoomImagem = z1
        videoAtual.PanXImagem = (cx - cnvLinhas.ActualWidth / 2) / b.Width
        videoAtual.PanYImagem = (cy - cnvLinhas.ActualHeight / 2) / b.Height
        LimitarPanImagem()
        RedesenharImagemZoom()
    End Sub

    Private Sub BdrVideo_PreviewMouseDown(sender As Object, e As MouseButtonEventArgs)
        If Not ImagemAberta() OrElse videoAtual.ZoomImagem <= 1.0001 Then Return
        If EmControleSobreVideo(TryCast(e.OriginalSource, DependencyObject)) Then Return
        ' Botão do meio sempre move; o esquerdo só quando não está editando linhas/medidas
        Dim meio = (e.ChangedButton = MouseButton.Middle)
        Dim esquerdoLivre = (e.ChangedButton = MouseButton.Left AndAlso Not modoLinhas AndAlso Not modoMedidas)
        If Not meio AndAlso Not esquerdoLivre Then Return
        panImagemAtivo = True
        panImagemInicio = e.GetPosition(cnvLinhas)
        panImagemX0 = videoAtual.PanXImagem
        panImagemY0 = videoAtual.PanYImagem
        bdrVideo.CaptureMouse()
        bdrVideo.Cursor = Cursors.SizeAll
        e.Handled = True
    End Sub

    Private Sub BdrVideo_PreviewMouseMove(sender As Object, e As MouseEventArgs)
        If Not panImagemAtivo Then Return
        Dim area = AreaVideoLinhas()
        If Not ImagemAberta() OrElse area.IsEmpty Then Return
        Dim b = TamanhoBaseImagem(area)
        If b.Width <= 0 OrElse b.Height <= 0 Then Return
        Dim pos = e.GetPosition(cnvLinhas)
        videoAtual.PanXImagem = panImagemX0 + (pos.X - panImagemInicio.X) / b.Width
        videoAtual.PanYImagem = panImagemY0 + (pos.Y - panImagemInicio.Y) / b.Height
        LimitarPanImagem()
        RedesenharImagemZoom()
    End Sub

    Private Sub BdrVideo_PreviewMouseUp(sender As Object, e As MouseButtonEventArgs)
        If Not panImagemAtivo Then Return
        panImagemAtivo = False
        bdrVideo.ReleaseMouseCapture()
        bdrVideo.ClearValue(FrameworkElement.CursorProperty)
        e.Handled = True
    End Sub

    Private Sub BtnZoomReset_Click(sender As Object, e As RoutedEventArgs)
        If Not ImagemAberta() Then Return
        videoAtual.ZoomImagem = 1
        videoAtual.PanXImagem = 0
        videoAtual.PanYImagem = 0
        RedesenharImagemZoom()
    End Sub
End Class
