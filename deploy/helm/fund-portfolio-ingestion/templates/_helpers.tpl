{{/* A CronJob takes names with up to 52 characters, and the migration adds a suffix. */}}
{{- define "ingestion.name" -}}
{{- $name := ternary .Release.Name (printf "%s-%s" .Release.Name .Chart.Name) (contains .Chart.Name .Release.Name) -}}
{{- $name | trunc 42 | trimSuffix "-" -}}
{{- end }}

{{- define "ingestion.selectorLabels" -}}
app.kubernetes.io/name: {{ .Chart.Name }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end }}

{{- define "ingestion.labels" -}}
{{ include "ingestion.selectorLabels" . }}
app.kubernetes.io/version: {{ .Values.image.tag | quote }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
helm.sh/chart: {{ printf "%s-%s" .Chart.Name .Chart.Version }}
{{- end }}

{{/* The pod of both jobs. Takes the root context, the command of the program and the service account. */}}
{{- define "ingestion.podTemplate" -}}
{{- $values := .root.Values -}}
metadata:
  labels:
    {{- include "ingestion.labels" .root | nindent 4 }}
    azure.workload.identity/use: "true"
spec:
  serviceAccountName: {{ .serviceAccount }}
  automountServiceAccountToken: false
  restartPolicy: Never
  securityContext:
    runAsNonRoot: true
    runAsUser: 1654
    runAsGroup: 1654
    seccompProfile:
      type: RuntimeDefault
  {{- with $values.imagePullSecrets }}
  imagePullSecrets:
    {{- toYaml . | nindent 4 }}
  {{- end }}
  containers:
    - name: ingestion
      image: "{{ required "Set image.repository." $values.image.repository }}:{{ required "Set image.tag." $values.image.tag }}"
      imagePullPolicy: {{ $values.image.pullPolicy }}
      args: [{{ .command }}]
      env:
        - name: Database__ConnectionString
          value: {{ required "Set database.connectionString." $values.database.connectionString | quote }}
        - name: Storage__ServiceUri
          value: {{ required "Set storage.serviceUri." $values.storage.serviceUri | quote }}
        - name: Storage__ContainerName
          value: {{ $values.storage.containerName | quote }}
        - name: FundList__Table
          value: {{ $values.fundList.table | quote }}
        - name: FundList__CnpjColumn
          value: {{ $values.fundList.cnpjColumn | quote }}
        - name: FundList__TickerColumn
          value: {{ $values.fundList.tickerColumn | quote }}
        - name: FundList__NameColumn
          value: {{ $values.fundList.nameColumn | quote }}
        - name: Logging__Console__FormatterName
          value: json
        {{- if $values.egressProxy.url }}
        - name: HTTPS_PROXY
          value: {{ $values.egressProxy.url | quote }}
        - name: NO_PROXY
          value: {{ $values.egressProxy.noProxy | quote }}
        {{- end }}
        {{- if $values.egressProxy.caConfigMap }}
        - name: SSL_CERT_DIR
          value: /etc/ssl/certs:/etc/ssl/proxy
        {{- end }}
        {{- if $values.telemetry.otlpEndpoint }}
        - name: OTEL_SERVICE_NAME
          value: {{ .root.Chart.Name }}
        - name: OTEL_EXPORTER_OTLP_ENDPOINT
          value: {{ $values.telemetry.otlpEndpoint | quote }}
        {{- end }}
        {{- range $name, $value := $values.settings }}
        - name: {{ $name }}
          value: {{ $value | quote }}
        {{- end }}
      resources:
        {{- toYaml $values.resources | nindent 8 }}
      securityContext:
        allowPrivilegeEscalation: false
        readOnlyRootFilesystem: true
        capabilities:
          drop: [ALL]
      {{- if $values.egressProxy.caConfigMap }}
      volumeMounts:
        - name: proxy-ca
          mountPath: /etc/ssl/proxy
          readOnly: true
      {{- end }}
  {{- with $values.egressProxy.caConfigMap }}
  volumes:
    - name: proxy-ca
      configMap:
        name: {{ . }}
  {{- end }}
  {{- with $values.nodeSelector }}
  nodeSelector:
    {{- toYaml . | nindent 4 }}
  {{- end }}
  {{- with $values.tolerations }}
  tolerations:
    {{- toYaml . | nindent 4 }}
  {{- end }}
  {{- with $values.affinity }}
  affinity:
    {{- toYaml . | nindent 4 }}
  {{- end }}
{{- end }}
