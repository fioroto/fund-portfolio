{{/* A Service takes names with up to 63 characters, and the migration adds a suffix. */}}
{{- define "api.name" -}}
{{- $name := ternary .Release.Name (printf "%s-%s" .Release.Name .Chart.Name) (contains .Chart.Name .Release.Name) -}}
{{- $name | trunc 53 | trimSuffix "-" -}}
{{- end }}

{{/* What the Service looks for. The migration has another component, so it receives no request. */}}
{{- define "api.selectorLabels" -}}
app.kubernetes.io/name: {{ .root.Chart.Name }}
app.kubernetes.io/instance: {{ .root.Release.Name }}
app.kubernetes.io/component: {{ .component }}
{{- end }}

{{- define "api.labels" -}}
{{ include "api.selectorLabels" . }}
app.kubernetes.io/version: {{ .root.Values.image.tag | quote }}
app.kubernetes.io/managed-by: {{ .root.Release.Service }}
helm.sh/chart: {{ printf "%s-%s" .root.Chart.Name .root.Chart.Version }}
{{- end }}

{{/* The pod of the API and of the migration. Takes the root context and the component: api or migration. */}}
{{- define "api.podTemplate" -}}
{{- $values := .root.Values -}}
{{- $isApi := eq .component "api" -}}
metadata:
  labels:
    {{- include "api.labels" . | nindent 4 }}
    azure.workload.identity/use: "true"
spec:
  serviceAccountName: {{ include "api.name" .root }}{{ if not $isApi }}-migration{{ end }}
  automountServiceAccountToken: false
  {{- if not $isApi }}
  restartPolicy: Never
  {{- end }}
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
    - name: {{ .component }}
      image: "{{ required "Set image.repository." $values.image.repository }}:{{ required "Set image.tag." $values.image.tag }}"
      imagePullPolicy: {{ $values.image.pullPolicy }}
      {{- if $isApi }}
      ports:
        - name: http
          containerPort: 8080
      # A database that does not answer takes the API out of the Service. Starting the API again would not help.
      livenessProbe:
        httpGet:
          path: /health/live
          port: http
      readinessProbe:
        httpGet:
          path: /health/ready
          port: http
        periodSeconds: 30
        timeoutSeconds: 10
      {{- else }}
      args: [migrate]
      {{- end }}
      env:
        - name: Database__ConnectionString
          value: {{ required "Set database.connectionString." $values.database.connectionString | quote }}
        {{- if $isApi }}
        - name: Authentication__Schemes__Bearer__Authority
          value: {{ required "Set authentication.authority." $values.authentication.authority | quote }}
        - name: Authentication__Schemes__Bearer__ValidAudiences__0
          value: {{ required "Set authentication.audience." $values.authentication.audience | quote }}
        {{- else }}
        - name: FundList__Table
          value: {{ $values.fundList.table | quote }}
        - name: FundList__CnpjColumn
          value: {{ $values.fundList.cnpjColumn | quote }}
        - name: FundList__TickerColumn
          value: {{ $values.fundList.tickerColumn | quote }}
        - name: FundList__NameColumn
          value: {{ $values.fundList.nameColumn | quote }}
        {{- end }}
        - name: Logging__Console__FormatterName
          value: json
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
