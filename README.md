# fund-portfolio

Traz da CVM as carteiras dos ETFs e fundos de uma lista e as grava em SQL Server, prontas para uma API mostrar. A CVM é a única fonte, e ninguém preenche, revisa ou aprova nada.

No arquivo da CVM, o BOVA11 tem duas linhas de `BBAS3`, uma das ações em carteira e outra das emprestadas, sem o nome da empresa. A API recebe uma só:

| AssetName | AssetDescription | Sector | Weight |
|---|---|---|---|
| Banco do Brasil | BBAS3, ação ordinária | Bancos | 1,874499 |

O que a API lê está em [docs/view-contract.md](docs/view-contract.md). O caminho da carteira, da CVM até a API, está desenhado em [docs/import-flow.md](docs/import-flow.md).

## Como funciona

É um programa de console em .NET 10, que roda todo dia às 9h como CronJob no AKS. O código é dividido em fatias (vertical slice). Cada uma é uma pasta de `src/FundPortfolio.Ingestion/Features`, com a leitura, a regra e o SQL dela:

| Fatia | O que faz | Grava |
|---|---|---|
| `DownloadSourceFiles` | Pergunta à CVM quais arquivos mudaram e baixa só esses | Zip no Blob, `SourceFile` |
| `ImportPortfolios` | Lê as carteiras dos fundos da lista e dos fundos em que eles investem, e confere se somam 100% | `Portfolio`, `Holding`, `DeclaredAsset` |
| `MatchIssuers` | Descobre que empresa emitiu cada ação e debênture | `Issuer` |
| `NameAssets` | Monta nome, descrição, emissor e setor | `Asset` |
| `ExpandPortfolios` | Troca a cota de um fundo pelo que há dentro dele e diz como mostrar o resultado | `LookThroughPortfolio`, `LookThroughHolding` |
| `PublishPortfolios` | Escolhe a carteira que a API mostra e até que dia | `Publication` |

A sétima, `MigrateDatabase`, cria e atualiza as tabelas e views. Ela roda antes de cada instalação ou atualização do programa, não todo dia.

- **Uma fatia não chama outra:** lê as tabelas que as anteriores gravaram. Se uma falha, as seguintes rodam com o que já está no banco, e o programa termina com erro.
- **Rodar de novo não muda nada.** Cada execução compara o que a CVM tem com o que já foi gravado. Se um dia falhar, o seguinte recupera. Um fundo novo na lista ganha os últimos 12 meses.
- **Carteira que não soma, está oculta, tem os preços de outro mês ou repete a do mês anterior não é publicada.** A API segue com a última boa, e `pub.vw_Coverage` diz o motivo. Repetida é a que tem o mesmo patrimônio da anterior, até o centavo.
- **A tela só mostra o que a CVM ainda tem.** Se a gestora oculta uma carteira já publicada, ou a troca por outra que não soma, ela sai da tela e volta o último mês bom. Depois de corrigir uma regra, `reprocess` faz o mesmo com o que a regra nova recusa.
- **Se a gestora oculta as carteiras novas, a última aberta continua na tela, com a data dela.** Há gestora de ETF que oculta cada uma por 90 dias. Por isso a de um ETF fica até o fim do quinto mês depois do dela, e `pub.vw_Coverage` diz até quando a seguinte está oculta.
- **Carteira velha demais sai da tela sozinha.** As views conferem a data, então ela sai mesmo que o programa pare de rodar.
- **Mudança de formato não passa calada.** O programa recusa o arquivo inteiro e termina com erro se faltar uma coluna, se aparecer um tipo de aplicação que ele não conhece, se um fundo da lista tiver posições e não tiver patrimônio, ou se a maioria das carteiras não fechar. A API segue com o que já tem.

FII não entra: a CVM o publica em outros arquivos. FIDC e FIP só entram quando estão no mesmo zip dos fundos; em novembro de 2026 eram 663 e 89.

## Rodar no seu computador

Você precisa do SDK do .NET 10 e do Docker.

```sh
docker compose up --detach
dotnet run --project src/FundPortfolio.Ingestion -- migrate
dotnet run --project src/FundPortfolio.Ingestion -- ingest
```

O primeiro comando sobe SQL Server, Blob e uma lista com dois fundos. O último baixa 372 MB da CVM e leva um ou dois minutos. Para ver o resultado:

```sh
docker compose exec sql /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P Local_123456 -d FundPortfolio -Q "select top 10 AssetName, AssetDescription, Weight from pub.vw_LookThroughHolding where Ticker = 'BOVA11' order by SortOrder"
```

| Comando | O que faz |
|---|---|
| `ingest` | Baixa o que mudou e refaz o que depende disso |
| `reprocess` | Relê todos os arquivos guardados no Blob, sem baixar. Use depois de mudar uma regra de leitura |
| `migrate` | Cria e atualiza tabelas e views |

O programa sai com 0 se tudo deu certo, 1 se alguma fatia falhou e 64 se não conhece o comando.

`dotnet test` roda os testes. Os de integração sobem SQL Server e Blob em contêiner.

## Instalar no AKS

1. **Imagem.** `docker build --file deploy/Dockerfile --tag <registro>/fund-portfolio-ingestion:<versão> .`

2. **Duas identidades gerenciadas**, sem senha. Cada uma precisa de uma credencial federada para a service account dela:

   | Identidade | Service account | Permissões |
   |---|---|---|
   | Captura | `fund-portfolio-ingestion` | Role `ingestion_writer` no banco e `Storage Blob Data Contributor` na conta de Blob |
   | Migração | `fund-portfolio-ingestion-migration` | `db_owner` no banco |

3. **Usuário da migração**, criado por um administrador do banco:

   ```sql
   create user [<identidade da migração>] from external provider;
   alter role db_owner add member [<identidade da migração>];
   ```

4. **Chart.** Copie [`values.yaml`](deploy/helm/fund-portfolio-ingestion/values.yaml), preencha o que está marcado como `Required` e o nome da tabela da lista, e instale. A migração roda antes de cada instalação ou atualização; se ela falhar, nada muda.

   ```sh
   helm upgrade --install fund-portfolio-ingestion deploy/helm/fund-portfolio-ingestion --values <seu arquivo>
   ```

5. **Os outros dois usuários.** A migração acabou de criar as roles:

   ```sql
   create user [<identidade da captura>] from external provider;
   alter role ingestion_writer add member [<identidade da captura>];

   create user [<identidade da API>] from external provider;
   alter role portfolio_reader add member [<identidade da API>];
   ```

6. **Primeira carga.** `kubectl create job --from=cronjob/fund-portfolio-ingestion first-load`

7. **Alerta.** Crie um para quando a última execução boa tiver mais de dois dias (`kube_cronjob_status_last_successful_time`). Ele cobre o Job que falhou e o que nem começou. É o único necessário: carteira recusada ou oculta não pede ação de ninguém.

A captura precisa de `dados.cvm.gov.br` na internet, além do SQL Server, do Blob e do login da Microsoft.

Se a tabela da lista estiver em outro banco, ou em um schema que não é do `dbo`, dê `select` nela às três identidades: migração, captura e API. No Azure SQL Database, a tabela precisa estar no mesmo banco.

## Configuração

Cada chave pode vir de variável de ambiente, com `__` no lugar de `:`. O chart cuida das obrigatórias; as demais entram em `settings`.

| Chave | Padrão | O que é |
|---|---|---|
| `Database:ConnectionString` | | Obrigatória |
| `Database:CommandTimeoutInSeconds` | 300 | |
| `Storage:ServiceUri` | | Obrigatória. Endereço da conta de Blob |
| `Storage:ContainerName` | `cvm-source-files` | |
| `FundList:Table`, `:CnpjColumn`, `:TickerColumn`, `:NameColumn` | `dbo.FundList`, `Cnpj`, `Ticker`, `FundName` | A tabela da lista. Só a migração lê estas chaves |
| `DownloadSourceFiles:MonthsToKeepUpToDate` | 12 | Meses que o programa confere na CVM todo dia |
| `ImportPortfolios:MaxUndetailed` | 0,05 | Diferença máxima entre a soma dos ativos e o patrimônio |
| `ImportPortfolios:MaxPriceDifference` | 0,005 | Diferença máxima entre o preço de uma ação e o dos outros fundos. Acima disso, a quantidade fica nula |
| `ImportPortfolios:MaxMispriced` | 0,50 | Parte máxima do patrimônio em ações com preço diferente do dos outros fundos. Acima disso, a carteira é recusada |
| `ExpandPortfolios:MaxHidden` | 0,20 | Acima disso, o fundo de dentro não é aberto |
| `ExpandPortfolios:MaxDepth` | 20 | Níveis de fundo dentro de fundo |
| `ExpandPortfolios:MaxUnidentified` | 0,20 | Acima desta parte em ativos que o arquivo não diz quais são, `Presentation` é `Unidentified` |
| `ExpandPortfolios:MinEtfGuarantee` | 0,15 | No ETF com futuros próprios e a partir desta parte em Tesouro Selic e compromissada, `Presentation` é `Futures`. Quem só aplica a sobra de caixa não passa de 4% |
| `ExpandPortfolios:MinFundGuarantee` | 0,80 | O mesmo, para os outros fundos, que também compram Tesouro Selic pelo rendimento |
| `ExpandPortfolios:MinSingleAsset` | 0,90 | A partir desta parte em um ativo só, `Presentation` é `SingleAsset` |
| `PublishPortfolios:MaxUnavailable` | 0,20 | Parte oculta máxima de uma carteira publicada |
| `PublishPortfolios:MaxEtfAgeInMonths` | 5 | Meses que a carteira de um ETF fica na tela depois do mês dela. Com menos, o ETF que oculta por 90 dias sai da tela antes de a carteira seguinte abrir |
| `PublishPortfolios:MaxFundAgeInMonths` | 8 | O mesmo, para os outros fundos, que podem ocultar a carteira por 180 dias |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | | Coletor do OpenTelemetry. Vazio, desliga |

Os limites vão de 0 a 1 e usam ponto: `0.05`.

## Criar uma fatia

1. Crie a pasta em `Features/`, com o nome do que ela faz: verbo e substantivo.
2. Ponha nela um `Handler`, que lê, chama a regra e grava; um `Store`, com o SQL; a regra, em classes que não conhecem banco nem rede; e um `Registration`, que registra tudo. `PublishPortfolios` é a menor e serve de modelo.
3. Inclua as duas linhas dela em `IngestionApplication.cs`: o registro e a posição na ordem.
4. Se precisar de tabela, crie um script com o próximo número em `MigrateDatabase/Scripts`. Script numerado roda uma vez, então não mude um que já foi para produção. Os que começam com `R` descrevem views e rodam em toda migração.
5. Escreva os testes na mesma pasta em `tests/`: a regra, com um trecho real do arquivo; a fatia, com o banco em contêiner.
6. Atualize o desenho e as tabelas em [docs/import-flow.md](docs/import-flow.md).

Um teste falha se uma fatia usar código de outra, se `Shared/` usar código de uma fatia ou se uma regra tocar em banco, Blob ou rede. Regra de negócio não entra em `Shared/`.

Código, logs, tabelas e colunas ficam em inglês. Os nomes de coluna da CVM ficam como ela os escreve.

## Fonte e licença dos dados

Fonte: [Portal Dados Abertos da CVM](https://dados.cvm.gov.br), sob a licença [ODbL](https://opendatacommons.org/licenses/odbl/1-0/). Dois pontos dela para levar ao jurídico antes de abrir a tela ao público:

- **Citação (cláusula 4.3).** A tela precisa dizer de onde vêm os dados e sob que licença.
- **Base derivada (4.4 e 4.6).** As tabelas que este programa grava são derivadas da base da CVM. O texto indica que mostrá-las em uma tela pública já obriga a oferecer a base ou o método que a gerou.
