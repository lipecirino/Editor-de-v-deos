Imports System.Globalization
Imports System.IO
Imports System.Text

' --- PACOTE PARA BANCO DE DADOS ---
' A cronoanálise continua gravada localmente (crono_cache.json). Este pacote é a ponte com um banco relacional:
' uma pasta com um CSV por tabela (videos, operacoes, medicoes) e o schema.sql que cria as tabelas.
' Formato técnico, igual em qualquer máquina: separador vírgula, ponto decimal, UTF-8 sem BOM, tempos em segundos,
' datas ISO 8601 em UTC e IDs GUID. A importação lê a mesma pasta e mescla pelo ID (não apaga nada local).
Partial Class MainWindow

    Private Const ARQ_VIDEOS As String = "videos.csv"
    Private Const ARQ_OPERACOES As String = "operacoes.csv"
    Private Const ARQ_MEDICOES As String = "medicoes.csv"
    Private Const ARQ_SCHEMA As String = "schema.sql"
    Private Shared ReadOnly Inv As CultureInfo = CultureInfo.InvariantCulture

    Private Shared Function TamanhoArquivo(caminho As String) As Long
        Try
            If Not String.IsNullOrWhiteSpace(caminho) AndAlso File.Exists(caminho) Then Return New FileInfo(caminho).Length
        Catch
        End Try
        Return 0
    End Function

    ' ===================== EXPORTAR =====================

    Private Sub BtnExportarBanco_Click(sender As Object, e As RoutedEventArgs)
        If videoAtual IsNot Nothing AndAlso Not videoAtual.EhImagem Then SalvarCronoAnaliseDoVideo(videoAtual)
        Dim videos = If(cacheGlobal?.Videos, New List(Of VideoCacheData)()).Where(Function(v) v.CronoAnalises.Count > 0).ToList()
        If videos.Count = 0 Then
            ConfirmacaoWindow.Avisar(Me, "Nada para exportar", "Não há registros de cronoanálise salvos.", TipoAviso.Informacao)
            Return
        End If

        Dim pastaBase As String
        Using dlg As New System.Windows.Forms.FolderBrowserDialog() With {
            .Description = "Escolha onde criar a pasta do pacote para banco de dados",
            .ShowNewFolderButton = True}
            If dlg.ShowDialog() <> System.Windows.Forms.DialogResult.OK Then Return
            pastaBase = dlg.SelectedPath
        End Using

        Dim pasta = Path.Combine(pastaBase, $"cronoanalise_banco_{Date.Now:yyyyMMdd_HHmmss}")
        Try
            Dim qtd = ExportarPacoteBanco(videos, pasta)
            ConfirmacaoWindow.Avisar(Me, "Pacote para banco exportado",
                $"{videos.Count} {If(videos.Count = 1, "vídeo", "vídeos")}, {qtd.Operacoes} operações e {qtd.Medicoes} medições em:{vbCrLf}{pasta}",
                TipoAviso.Sucesso)
        Catch ex As Exception
            ConfirmacaoWindow.Avisar(Me, "Não foi possível exportar o pacote", ex.Message, TipoAviso.Erro)
        End Try
    End Sub

    Private Shared Function ExportarPacoteBanco(videos As List(Of VideoCacheData), pasta As String) As (Operacoes As Integer, Medicoes As Integer)
        Directory.CreateDirectory(pasta)
        Dim utf8 As New UTF8Encoding(False)
        Dim nOps = 0, nMed = 0

        Using sv As New StreamWriter(Path.Combine(pasta, ARQ_VIDEOS), False, utf8),
              so As New StreamWriter(Path.Combine(pasta, ARQ_OPERACOES), False, utf8),
              sm As New StreamWriter(Path.Combine(pasta, ARQ_MEDICOES), False, utf8)
            sv.NewLine = vbCrLf : so.NewLine = vbCrLf : sm.NewLine = vbCrLf
            sv.WriteLine("id,nome,caminho,tamanho_bytes")
            so.WriteLine("id,video_id,operacao,cliente,numero_amostras,criado_em,criado_por,alterado_em,alterado_por")
            sm.WriteLine("operacao_id,ordem,inicio_s,fim_s,duracao_s")

            For Each v In videos
                sv.WriteLine(MontarLinhaCsv(v.Id, v.NomeVideo, v.CaminhoVideo, v.TamanhoBytes.ToString(Inv)))
                For Each c In v.CronoAnalises
                    nOps += 1
                    so.WriteLine(MontarLinhaCsv(c.Id, v.Id, c.Operacao, c.Cliente, c.NumeroAmostras.ToString(Inv),
                                          DataIso(c.CriadoEm), c.CriadoPor, DataIso(c.AlteradoEm), c.AlteradoPor))
                    For Each m In c.Medicoes.OrderBy(Function(x) x.Ordem)
                        nMed += 1
                        Dim dur = If(m.Fim > m.Inicio, Num(m.Fim - m.Inicio), "")
                        sm.WriteLine(MontarLinhaCsv(c.Id, m.Ordem.ToString(Inv), Num(m.Inicio), Num(m.Fim), dur))
                    Next
                Next
            Next
        End Using

        File.WriteAllText(Path.Combine(pasta, ARQ_SCHEMA), SchemaSql(), utf8)
        Return (nOps, nMed)
    End Function

    Private Shared Function SchemaSql() As String
        Return $"-- Cronoanálise - Editor de vídeos (formato {CacheGlobal.VERSAO_ATUAL})
-- Tabelas para receber os CSVs desta pasta (separador vírgula, ponto decimal, UTF-8, 1ª linha = cabeçalho).
-- IDs são GUIDs em texto. Datas em UTC, ISO 8601 (ex.: 2026-12-02T14:30:00Z).
-- SQL Server: troque TIMESTAMP por DATETIME2. Oracle: VARCHAR funciona como VARCHAR2.
-- duracao_s em medicoes.csv é só conveniência (fim_s - inicio_s); a importação a ignora.

CREATE TABLE crono_video (
    id             VARCHAR(36)   NOT NULL PRIMARY KEY,
    nome           VARCHAR(260)  NOT NULL,
    caminho        VARCHAR(1000),
    tamanho_bytes  NUMERIC(19)
);

CREATE TABLE crono_operacao (
    id               VARCHAR(36)   NOT NULL PRIMARY KEY,
    video_id         VARCHAR(36)   NOT NULL REFERENCES crono_video (id),
    operacao         VARCHAR(500),
    cliente          VARCHAR(200),
    numero_amostras  INTEGER       NOT NULL,
    criado_em        TIMESTAMP,
    criado_por       VARCHAR(100),
    alterado_em      TIMESTAMP,
    alterado_por     VARCHAR(100)
);

CREATE TABLE crono_medicao (
    operacao_id  VARCHAR(36)    NOT NULL REFERENCES crono_operacao (id),
    ordem        INTEGER        NOT NULL,
    inicio_s     DECIMAL(12,3)  NOT NULL,
    fim_s        DECIMAL(12,3)  NOT NULL,
    duracao_s    DECIMAL(12,3),
    PRIMARY KEY (operacao_id, ordem)
);

CREATE INDEX ix_crono_operacao_video ON crono_operacao (video_id);
"
    End Function

    Private Shared Function Num(v As Double) As String
        Return v.ToString("0.0##", Inv)
    End Function

    Private Shared Function DataIso(d As DateTime?) As String
        If Not d.HasValue Then Return ""
        Return DateTime.SpecifyKind(d.Value, DateTimeKind.Utc).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv)
    End Function

    Private Shared Function MontarLinhaCsv(ParamArray campos As String()) As String
        Return String.Join(",", campos.Select(Function(c) CampoCsv(c)))
    End Function

    ' RFC 4180: aspas quando há vírgula, aspas ou quebra de linha
    Private Shared Function CampoCsv(c As String) As String
        c = If(c, "")
        If c.IndexOfAny({","c, """"c, ControlChars.Cr, ControlChars.Lf}) >= 0 Then Return """" & c.Replace("""", """""") & """"
        Return c
    End Function

    ' ===================== IMPORTAR =====================

    Private Sub BtnImportarBanco_Click(sender As Object, e As RoutedEventArgs)
        Dim pasta As String
        Using dlg As New System.Windows.Forms.FolderBrowserDialog() With {
            .Description = $"Escolha a pasta do pacote (com {ARQ_VIDEOS}, {ARQ_OPERACOES} e {ARQ_MEDICOES})",
            .ShowNewFolderButton = False}
            If dlg.ShowDialog() <> System.Windows.Forms.DialogResult.OK Then Return
            pasta = dlg.SelectedPath
        End Using

        Dim faltando = {ARQ_VIDEOS, ARQ_OPERACOES, ARQ_MEDICOES}.Where(Function(a) Not File.Exists(Path.Combine(pasta, a))).ToList()
        If faltando.Count > 0 Then
            ConfirmacaoWindow.Avisar(Me, "Pasta incompleta", "Faltam os arquivos: " & String.Join(", ", faltando), TipoAviso.Erro)
            Return
        End If

        Dim lido As CacheGlobal
        Dim avisosLeitura As New List(Of String)()
        Try
            lido = LerPacoteBanco(pasta, avisosLeitura)
        Catch ex As Exception
            ConfirmacaoWindow.Avisar(Me, "Não foi possível ler o pacote", ex.Message, TipoAviso.Erro)
            Return
        End Try

        ' O que está no grid agora entra no cache antes da mescla, e depois é recarregado já mesclado
        If videoAtual IsNot Nothing AndAlso Not videoAtual.EhImagem Then SalvarCronoAnaliseDoVideo(videoAtual)
        If cacheGlobal Is Nothing Then cacheGlobal = New CacheGlobal()
        Dim r = MesclarPacote(cacheGlobal, lido)
        SalvarCache()

        If videoAtual IsNot Nothing AndAlso Not videoAtual.EhImagem Then CarregarCronoAnaliseDoVideo(videoAtual)
        For Each item In lstGaleria.Items
            Dim vt = TryCast(item, VideoTarefa)
            If vt IsNot Nothing AndAlso Not vt.EhImagem AndAlso CacheTemCronoAnalise(vt.Caminho) Then vt.TemCronoAnalise = True
        Next
        If visaoTodosVideos Then DefinirVisaoTodosVideos(True)

        Dim msg As New StringBuilder()
        msg.AppendLine($"{r.Novas} operações novas, {r.Atualizadas} atualizadas, {r.Mantidas} mantidas (a versão local era igual ou mais recente).")
        If r.VideosNovos > 0 Then msg.AppendLine($"{r.VideosNovos} vídeos que não estavam no cache foram adicionados.")
        For Each a In avisosLeitura.Concat(r.Avisos).Take(8)
            msg.AppendLine("• " & a)
        Next
        Dim totalAvisos = avisosLeitura.Count + r.Avisos.Count
        If totalAvisos > 8 Then msg.AppendLine($"… e mais {totalAvisos - 8} avisos.")
        ConfirmacaoWindow.Avisar(Me, "Pacote importado", msg.ToString().TrimEnd(),
                                 If(totalAvisos > 0, TipoAviso.Informacao, TipoAviso.Sucesso))
    End Sub

    ' Lê os 3 CSVs num CacheGlobal (as colunas são achadas pelo nome do cabeçalho, em qualquer ordem)
    Private Shared Function LerPacoteBanco(pasta As String, avisos As List(Of String)) As CacheGlobal
        Dim resultado As New CacheGlobal() With {.Versao = CacheGlobal.VERSAO_ATUAL}
        Dim porVideo As New Dictionary(Of String, VideoCacheData)(StringComparer.OrdinalIgnoreCase)
        Dim porOperacao As New Dictionary(Of String, CronoAnaliseCacheEntry)(StringComparer.OrdinalIgnoreCase)

        For Each l In LerTabelaCsv(Path.Combine(pasta, ARQ_VIDEOS), "id", "nome")
            Dim id = l("id")
            If id = "" OrElse porVideo.ContainsKey(id) Then avisos.Add($"{ARQ_VIDEOS}: vídeo sem ID ou repetido ignorado ({l("nome")})") : Continue For
            Dim v As New VideoCacheData() With {.Id = id, .NomeVideo = l("nome"), .CaminhoVideo = l("caminho"),
                                                 .TamanhoBytes = CLng(LerDouble(l("tamanho_bytes"))), .TemCronoAnalise = True}
            If v.NomeVideo = "" Then v.NomeVideo = Path.GetFileName(v.CaminhoVideo)
            porVideo(id) = v
            resultado.Videos.Add(v)
        Next

        For Each l In LerTabelaCsv(Path.Combine(pasta, ARQ_OPERACOES), "id", "video_id")
            Dim id = l("id")
            Dim v As VideoCacheData = Nothing
            If id = "" OrElse porOperacao.ContainsKey(id) Then avisos.Add($"{ARQ_OPERACOES}: operação sem ID ou repetida ignorada") : Continue For
            If Not porVideo.TryGetValue(l("video_id"), v) Then avisos.Add($"{ARQ_OPERACOES}: operação {id} aponta para vídeo inexistente") : Continue For
            Dim c As New CronoAnaliseCacheEntry() With {
                .Id = id, .Operacao = l("operacao"), .Cliente = l("cliente"),
                .NumeroAmostras = Math.Max(0, CInt(LerDouble(l("numero_amostras")))),
                .CriadoEm = LerData(l("criado_em")), .CriadoPor = l("criado_por"),
                .AlteradoEm = LerData(l("alterado_em")), .AlteradoPor = l("alterado_por")}
            porOperacao(id) = c
            v.CronoAnalises.Add(c)
        Next

        For Each l In LerTabelaCsv(Path.Combine(pasta, ARQ_MEDICOES), "operacao_id", "ordem", "inicio_s", "fim_s")
            Dim c As CronoAnaliseCacheEntry = Nothing
            If Not porOperacao.TryGetValue(l("operacao_id"), c) Then avisos.Add($"{ARQ_MEDICOES}: medição de operação inexistente ({l("operacao_id")})") : Continue For
            Dim ordem = CInt(LerDouble(l("ordem")))
            If ordem < 1 OrElse ordem > CronoAnaliseEntry.NUM_PARES Then avisos.Add($"{ARQ_MEDICOES}: ordem {ordem} fora de 1 a {CronoAnaliseEntry.NUM_PARES} ignorada") : Continue For
            If c.Medicoes.Any(Function(m) m.Ordem = ordem) Then avisos.Add($"{ARQ_MEDICOES}: ordem {ordem} repetida na operação {c.Id}") : Continue For
            c.Medicoes.Add(New MedicaoCache With {.Ordem = ordem, .Inicio = Math.Max(0, LerDouble(l("inicio_s"))), .Fim = Math.Max(0, LerDouble(l("fim_s")))})
        Next

        Return resultado
    End Function

    Private Class ResultadoMescla
        Public Novas As Integer, Atualizadas As Integer, Mantidas As Integer, VideosNovos As Integer
        Public Avisos As New List(Of String)()
    End Class

    ' Vídeo: pelo ID; senão pelo caminho; senão pelo nome + tamanho. Operação: pelo ID; a mais recente (alterado_em) vence.
    Private Shared Function MesclarPacote(destino As CacheGlobal, origem As CacheGlobal) As ResultadoMescla
        Dim r As New ResultadoMescla()
        For Each vo In origem.Videos
            Dim vd = destino.Videos.FirstOrDefault(Function(x) String.Equals(x.Id, vo.Id, StringComparison.OrdinalIgnoreCase))
            If vd Is Nothing AndAlso vo.CaminhoVideo <> "" Then
                vd = destino.Videos.FirstOrDefault(Function(x) String.Equals(x.CaminhoVideo, vo.CaminhoVideo, StringComparison.OrdinalIgnoreCase))
            End If
            If vd Is Nothing AndAlso vo.TamanhoBytes > 0 Then
                vd = destino.Videos.FirstOrDefault(Function(x) x.TamanhoBytes = vo.TamanhoBytes AndAlso
                                                       String.Equals(x.NomeVideo, vo.NomeVideo, StringComparison.OrdinalIgnoreCase))
            End If
            If vd Is Nothing Then
                vd = New VideoCacheData() With {.Id = vo.Id, .NomeVideo = vo.NomeVideo, .CaminhoVideo = vo.CaminhoVideo, .TamanhoBytes = vo.TamanhoBytes}
                destino.Videos.Add(vd)
                r.VideosNovos += 1
            End If

            For Each co In vo.CronoAnalises
                ' A mesma operação pode estar em outro vídeo local (vídeo reidentificado): procura em todos
                Dim donoLocal As VideoCacheData = Nothing
                Dim cl As CronoAnaliseCacheEntry = Nothing
                For Each v In destino.Videos
                    cl = v.CronoAnalises.FirstOrDefault(Function(x) String.Equals(x.Id, co.Id, StringComparison.OrdinalIgnoreCase))
                    If cl IsNot Nothing Then donoLocal = v : Exit For
                Next

                If cl Is Nothing Then
                    vd.CronoAnalises.Add(co)
                    r.Novas += 1
                ElseIf co.AlteradoEm.GetValueOrDefault() > cl.AlteradoEm.GetValueOrDefault() Then
                    donoLocal.CronoAnalises(donoLocal.CronoAnalises.IndexOf(cl)) = co
                    If donoLocal IsNot vd Then
                        donoLocal.CronoAnalises.Remove(co)
                        vd.CronoAnalises.Add(co)
                    End If
                    r.Atualizadas += 1
                Else
                    r.Mantidas += 1
                End If
            Next
            vd.TemCronoAnalise = vd.CronoAnalises.Count > 0
            If vd.CaminhoVideo <> "" AndAlso Not File.Exists(vd.CaminhoVideo) Then
                r.Avisos.Add($"Vídeo não encontrado nesta máquina: {vd.CaminhoVideo}")
            End If
        Next
        Return r
    End Function

    Private Shared Function LerDouble(t As String) As Double
        Dim v As Double
        Return If(Double.TryParse(If(t, "").Trim(), NumberStyles.Float, Inv, v), v, 0)
    End Function

    Private Shared Function LerData(t As String) As DateTime?
        Dim d As DateTime
        If DateTime.TryParse(If(t, "").Trim(), Inv, DateTimeStyles.AdjustToUniversal Or DateTimeStyles.AssumeUniversal, d) Then Return d
        Return Nothing
    End Function

    ' Lê um CSV (RFC 4180, vírgula) como lista de linhas indexadas pelo nome da coluna (em minúsculas)
    Private Shared Function LerTabelaCsv(caminho As String, ParamArray obrigatorias As String()) As List(Of Dictionary(Of String, String))
        Dim registros = ParseCsv(File.ReadAllText(caminho, Encoding.UTF8))
        If registros.Count = 0 Then Throw New InvalidDataException($"{Path.GetFileName(caminho)} está vazio.")
        Dim cab = registros(0).Select(Function(c) c.Trim().ToLowerInvariant()).ToList()
        Dim faltam = obrigatorias.Where(Function(o) Not cab.Contains(o)).ToList()
        If faltam.Count > 0 Then Throw New InvalidDataException($"{Path.GetFileName(caminho)}: faltam as colunas {String.Join(", ", faltam)}.")

        Dim linhas As New List(Of Dictionary(Of String, String))()
        For i = 1 To registros.Count - 1
            Dim reg = registros(i)
            If reg.All(Function(c) c.Trim() = "") Then Continue For
            Dim d As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            For c = 0 To cab.Count - 1
                d(cab(c)) = If(c < reg.Count, reg(c).Trim(), "")
            Next
            ' Colunas opcionais ausentes viram texto vazio
            For Each k In ColunasOpcionais
                If Not d.ContainsKey(k) Then d(k) = ""
            Next
            linhas.Add(d)
        Next
        Return linhas
    End Function

    Private Shared ReadOnly ColunasOpcionais As String() = {"nome", "caminho", "tamanho_bytes", "operacao", "cliente", "numero_amostras",
                                                           "criado_em", "criado_por", "alterado_em", "alterado_por"}

    Private Shared Function ParseCsv(texto As String) As List(Of List(Of String))
        Dim registros As New List(Of List(Of String))()
        Dim atual As New List(Of String)()
        Dim campo As New StringBuilder()
        Dim aspas = False
        Dim i = 0
        If texto.Length > 0 AndAlso texto(0) = ChrW(&HFEFF) Then i = 1
        While i < texto.Length
            Dim ch = texto(i)
            If aspas Then
                If ch = """"c Then
                    If i + 1 < texto.Length AndAlso texto(i + 1) = """"c Then campo.Append(""""c) : i += 1 Else aspas = False
                Else
                    campo.Append(ch)
                End If
            ElseIf ch = """"c Then
                aspas = True
            ElseIf ch = ","c Then
                atual.Add(campo.ToString()) : campo.Clear()
            ElseIf ch = ControlChars.Cr OrElse ch = ControlChars.Lf Then
                If ch = ControlChars.Cr AndAlso i + 1 < texto.Length AndAlso texto(i + 1) = ControlChars.Lf Then i += 1
                atual.Add(campo.ToString()) : campo.Clear()
                registros.Add(atual) : atual = New List(Of String)()
            Else
                campo.Append(ch)
            End If
            i += 1
        End While
        If campo.Length > 0 OrElse atual.Count > 0 Then atual.Add(campo.ToString()) : registros.Add(atual)
        Return registros
    End Function
End Class
