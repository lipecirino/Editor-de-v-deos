Imports System.IO
Imports System.IO.Pipes
Imports System.Threading
Imports System.Windows.Threading

' --- MODO ESCRAVO (controlado pelo Balanceamento) ---
' Editor de vídeos.exe --escravo --pai <pid> --video "<caminho>" --operacao "<nome>"
'
' O Balanceamento usa o editor só como player da cronoanálise:
' - janela enxuta: sem galeria, cortes, exportação nem ferramentas de edição; grid de cronoanálise só leitura;
' - reproduz em loop os trechos cronometrados da operação (mesma função do botão "visualizar" da linha);
' - nunca grava o crono_cache.json (quem edita é o editor aberto normalmente);
' - instância única: novos pedidos chegam pelo pipe PIPE_ESCRAVO e reaproveitam a mesma janela;
' - fecha junto com o Balanceamento (processo --pai).
' Sem --escravo, --video/--operacao só abrem o vídeo na operação, com o editor completo.
Partial Class MainWindow

    Public Const PIPE_ESCRAVO As String = "RGO.EditorDeVideos.Escravo"

    Public Property ModoEscravo As Boolean

    Private _argVideo As String
    Private _argOperacao As String
    Private _argPai As Integer
    Private _ctsPipe As CancellationTokenSource

    Protected Overrides Sub OnContentRendered(e As EventArgs)
        MyBase.OnContentRendered(e)
        LerArgumentos()
        If ModoEscravo Then IniciarModoEscravo()
        If Not String.IsNullOrWhiteSpace(_argVideo) Then AbrirVideoNaOperacao(_argVideo, _argOperacao)
    End Sub

    Private Sub LerArgumentos()
        Dim args = Environment.GetCommandLineArgs()
        For i = 1 To args.Length - 1
            Dim prox = If(i + 1 < args.Length, args(i + 1), Nothing)
            Select Case args(i).ToLowerInvariant()
                Case "--escravo" : ModoEscravo = True
                Case "--video" : _argVideo = prox
                Case "--operacao" : _argOperacao = prox
                Case "--pai" : Integer.TryParse(prox, _argPai)
            End Select
        Next
    End Sub

    ' ── Interface enxuta ──────────────────────────────────────────────
    Private Sub IniciarModoEscravo()
        colGaleria.Width = New GridLength(0)
        gridGaleria.Visibility = Visibility.Collapsed

        ' Edição, cortes e exportação ficam fora; sobram player, velocidade, som e tema
        For Each el As UIElement In {btnRegistrarTempo, btnModoCrono, btnPropriedades, btnConfigAtalhos,
                                     btnGirarEsquerda, btnGirarDireita, btnLinhas, btnMedidas,
                                     btnCronoTodosVideos, btnCronoAnalise, btnExportarCrono, btnLimparCrono, btnMaisCrono}
            el.Visibility = Visibility.Collapsed
        Next
        gridCrono.IsReadOnly = True

        ' Sem a área inferior (lista de cronoanálises / cortes): só o player e a linha do tempo,
        ' que mostra a faixa do vídeo da operação
        gridInferior.Visibility = Visibility.Collapsed
        gridSplitterCrono.Visibility = Visibility.Collapsed
        gridConteudo.RowDefinitions(2).MinHeight = 0
        gridConteudo.RowDefinitions(2).Height = New GridLength(0)

        Title = "Editor de vídeos · reprodução do Balanceamento"
        AddHandler Closed, Sub() _ctsPipe?.Cancel()
        ObservarProcessoPai()
        EscutarPipe()
    End Sub

    Private Sub ObservarProcessoPai()
        If _argPai <= 0 Then Return
        Try
            Dim pai = Process.GetProcessById(_argPai)
            pai.EnableRaisingEvents = True
            AddHandler pai.Exited, Sub() Dispatcher.BeginInvoke(Sub() Close())
        Catch
            ' Pai já fechou
            Dispatcher.BeginInvoke(Sub() Close())
        End Try
    End Sub

    ' Cada conexão traz uma linha: "<caminho do vídeo>\t<operação>"
    Private Sub EscutarPipe()
        _ctsPipe = New CancellationTokenSource()
        Dim token = _ctsPipe.Token
        Dim t As New Thread(Sub()
                                While Not token.IsCancellationRequested
                                    Try
                                        Using servidor As New NamedPipeServerStream(PIPE_ESCRAVO, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous)
                                            servidor.WaitForConnectionAsync(token).Wait()
                                            Using leitor As New StreamReader(servidor, Text.Encoding.UTF8)
                                                Dim linha = leitor.ReadLine()
                                                If String.IsNullOrEmpty(linha) Then Continue While
                                                Dim partes = linha.Split(ControlChars.Tab)
                                                Dim video = partes(0)
                                                Dim op = If(partes.Length > 1, partes(1), Nothing)
                                                Dispatcher.BeginInvoke(Sub() ReceberPedido(video, op))
                                            End Using
                                        End Using
                                    Catch
                                        If token.IsCancellationRequested Then Exit While
                                        Thread.Sleep(200)
                                    End Try
                                End While
                            End Sub) With {.IsBackground = True, .Name = "PipeEscravo"}
        t.Start()
    End Sub

    Private Sub ReceberPedido(video As String, operacao As String)
        If WindowState = WindowState.Minimized Then WindowState = WindowState.Normal
        Activate()
        Topmost = True : Topmost = False
        AbrirVideoNaOperacao(video, operacao)
    End Sub

    ' ── Abrir o vídeo e travar a reprodução nos trechos da operação ──
    Private Sub AbrirVideoNaOperacao(caminho As String, operacao As String)
        If Not File.Exists(caminho) Then
            ConfirmacaoWindow.Avisar(Me, "Vídeo não encontrado", "O arquivo não existe mais neste caminho:" & vbCrLf & caminho, TipoAviso.Atencao)
            Return
        End If

        ' No modo escravo relê o cache a cada pedido: pega o que foi cronometrado no editor principal
        If ModoEscravo Then CarregarCache()

        Dim alvo As VideoTarefa = Nothing
        For Each item In lstGaleria.Items
            Dim v = TryCast(item, VideoTarefa)
            If v IsNot Nothing AndAlso v.Caminho.Equals(caminho, StringComparison.OrdinalIgnoreCase) Then alvo = v : Exit For
        Next
        If alvo Is Nothing Then
            AdicionarVideoGaleria(caminho)
            alvo = TryCast(lstGaleria.Items(lstGaleria.Items.Count - 1), VideoTarefa)
        End If
        If alvo Is Nothing Then Return

        btnModoCrono.IsChecked = True
        If ReferenceEquals(lstGaleria.SelectedItem, alvo) Then
            ' Mesmo vídeo: recarrega as linhas (o cache pode ter mudado)
            LimparPreviewCrono()
            CarregarCronoAnaliseDoVideo(alvo)
        Else
            lstGaleria.SelectedItem = alvo
        End If
        lstGaleria.ScrollIntoView(alvo)

        If String.IsNullOrWhiteSpace(operacao) Then Return
        Dim entry = cronoEntries.FirstOrDefault(Function(c) String.Equals(If(c.Operacao, "").Trim(), operacao.Trim(), StringComparison.OrdinalIgnoreCase))
        If entry Is Nothing Then Return
        ' O grid seleciona por célula (SelectionUnit=Cell): SelectedItem lança exceção
        Try
            gridCrono.SelectedCells.Clear()
            If gridCrono.Columns.Count > 0 Then
                Dim celula As New DataGridCellInfo(entry, gridCrono.Columns(0))
                gridCrono.CurrentCell = celula
                gridCrono.SelectedCells.Add(celula)
            End If
            gridCrono.ScrollIntoView(entry)
        Catch
        End Try
        If ModoEscravo Then Title = $"{operacao} · {Path.GetFileName(caminho)} — reprodução do Balanceamento"

        ' Espera o vídeo abrir para posicionar no primeiro trecho e travar a reprodução nos trechos
        Dim inicio = Environment.TickCount
        Dim espera As New DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(150)}
        AddHandler espera.Tick, Sub()
                                    Dim pronto = VisualizadorVideo.NaturalDuration.HasTimeSpan
                                    If Not pronto AndAlso Environment.TickCount - inicio < 10000 Then Return
                                    espera.Stop()
                                    If Not ReferenceEquals(videoAtual, alvo) Then Return
                                    If Not (ReferenceEquals(entry, previewEntry) AndAlso previewTrava) Then AlternarVisualizacaoCrono(entry)
                                    If mediaClock IsNot Nothing AndAlso mediaClock.IsPaused Then
                                        mediaClock.Controller.Resume()
                                        AtualizarEstadoPlayPause(True)
                                    End If
                                End Sub
        espera.Start()
    End Sub

End Class
