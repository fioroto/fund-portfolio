# fund-portfolio

Traz da CVM as carteiras dos ETFs e fundos de uma lista e as grava em SQL Server, prontas para a tela. A CVM é a única fonte, e ninguém preenche, revisa ou aprova nada.

São duas partes:

- **Um script em Python**, em [`capture`](capture), com toda a regra: baixa os arquivos, trata os dados e decide quais carteiras estão liberadas.
- **Uma API em .NET**, em [`src`](src), que só grava e lê. Cada carteira já chega marcada como liberada ou não.

Elas rodam em lugares diferentes: o script, em uma máquina que acessa a CVM; a API, perto do banco.

No arquivo da CVM, o BOVA11 tem duas linhas de `BBAS3`, uma das ações em carteira e outra das emprestadas, sem o nome da empresa. A tela recebe uma só:

| AssetName | AssetDescription | Sector | Weight |
|---|---|---|---|
| Banco do Brasil | BBAS3, ação ordinária | Bancos | 1,874499 |

| Documento | O que traz |
|---|---|
| [docs/view-contract.md](docs/view-contract.md) | As views que a tela lê |
| [docs/openapi.json](docs/openapi.json) | As chamadas da API |
| [docs/import-flow.md](docs/import-flow.md) | O caminho da carteira, da CVM até a tela, em dois desenhos |

## Como funciona

### O script

Roda uma vez por dia. Sete pastas de `capture/fund_capture/features` trabalham em ordem:

| Pasta | O que faz |
|---|---|
| `download_source_files` | Pergunta à CVM quais arquivos mudaram e baixa só esses |
| `import_portfolios` | Lê as carteiras dos fundos da lista e dos fundos em que eles investem, e confere se somam 100% |
| `match_issuers` | Descobre que empresa emitiu cada ação e debênture |
| `name_assets` | Monta nome, descrição, emissor e setor |
| `expand_portfolios` | Troca a cota de um fundo pelo que há dentro dele e diz como mostrar o resultado |
| `release_portfolios` | Decide se a carteira está liberada e até que dia ela fica na tela |
| `send_portfolios` | Compara com o que a API já tem e envia só o que mudou |

- **Carteira que não soma, está oculta, tem os preços de outro mês ou repete a do mês anterior não é liberada.** Ela vai à API sem números, só com o motivo, e a tela segue com a última boa. Repetida é a que tem o mesmo patrimônio da anterior, até o centavo.
- **Rodar de novo não muda nada.** O script refaz as contas dos últimos 12 meses e envia só a diferença. Se um dia falhar, o seguinte recupera. Um fundo novo na lista ganha os 12 meses, e uma regra corrigida vale para todos eles.
- **A tela só mostra o que a CVM ainda tem.** Se a gestora oculta uma carteira que estava liberada, ou a troca por outra que não soma, ela sai da tela e volta o último mês bom.
- **Se a gestora oculta as carteiras novas, a última aberta continua na tela, com a data dela.** Há gestora de ETF que oculta cada uma por 90 dias. Por isso a de um ETF fica até o fim do quinto mês depois do dela, e `pub.vw_Coverage` diz até quando a seguinte está oculta.
- **Carteira velha demais sai da tela sozinha.** As views conferem a data, então ela sai mesmo que o script pare de rodar.
- **Mudança de formato não passa calada.** O script recusa o arquivo inteiro, usa a versão anterior dele e termina com erro se faltar uma coluna, se aparecer um tipo de aplicação que ele não conhece, se um fundo da lista tiver posições e não tiver patrimônio, ou se a maioria das carteiras não fechar.
- **Um erro grande não esvazia a tela.** Quando mais de 20% das carteiras liberadas seriam bloqueadas de uma vez, o script não envia nada e termina com erro.

FII não entra: a CVM o publica em outros arquivos. FIDC e FIP só entram quando estão no mesmo zip dos fundos; em novembro de 2026 eram 663 e 89.

### A API

| Chamada | O que faz |
|---|---|
| `GET /funds` | Devolve a sua lista de fundos |
| `GET /portfolios` | Devolve o que está gravado, sem os números: fundo, mês, se está liberada e por que não |
| `PUT /funds/{cnpj}/portfolios/{referenceDate}` | Grava a carteira inteira de um fundo em um mês, no lugar da que havia |
| `GET` no mesmo endereço | Devolve a carteira |
| `DELETE` no mesmo endereço | Apaga a carteira |

- **Ela confere a forma, não o conteúdo.** Recusa campo que falta, texto comprido demais, CNPJ com 13 posições e data que não é fim de mês. Quem diz se a soma fecha é o script.
- **Grava tudo ou nada.** A carteira e os ativos entram na mesma transação. Se algo falha no meio, fica a versão anterior.
- **Só entra quem tem o papel `Portfolios.Write` no token.**
- **O banco guarda cada versão trocada ou apagada**, com o dia e a hora em UTC. Para ver como a carteira de novembro estava em 10/12:

  ```sql
  select SortOrder, AssetName, Weight
  from portfolio.Holding for system_time as of '2026-12-10T12:00:00'
  where Cnpj = '10406511000161' and ReferenceDate = '2026-11-30'
  order by SortOrder;
  ```

As tabelas são duas: `portfolio.Portfolio`, com uma linha por fundo e mês, e `portfolio.Holding`, com os ativos. A tela não as lê: lê as quatro views do schema `pub`.

## Rodar no seu computador

Você precisa do Docker, do SDK do .NET 10 e do Python 3.11 ou mais novo, que no Linux costuma ser o comando `python3`. O script não usa nenhum pacote além do Python.

1. Suba o banco, crie as tabelas e um token, e deixe a API rodando:

   ```sh
   docker compose up --detach
   dotnet run --project src/FundPortfolio.Api -- migrate
   dotnet user-jwts create --project src/FundPortfolio.Api --role Portfolios.Write --output token
   dotnet run --project src/FundPortfolio.Api
   ```

   O primeiro comando já cria uma lista com dois fundos. O terceiro mostra o token, que vale três meses. Ele vem antes do último porque a API só lê a chave dos tokens quando começa.

2. Copie `capture/settings.example.toml` para `capture/settings.toml` e troque `base_address` por `"http://localhost:5080"`.

3. Em outro terminal, rode o script com o token:

   ```sh
   cd capture
   export API_TOKEN=<token>        # no PowerShell: $env:API_TOKEN = "<token>"
   python -m fund_capture
   ```

   A primeira execução baixa 400 MB da CVM e leva um ou dois minutos.

4. Veja o resultado, na raiz do projeto:

   ```sh
   docker compose exec sql /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P Local_123456 -d FundPortfolio -Q "select top 10 AssetName, AssetDescription, Weight from pub.vw_LookThroughHolding where Ticker = 'BOVA11' order by SortOrder"
   ```

O script sai com 0 se tudo deu certo, 1 se algo falhou e 2 se a configuração está errada. O log diz o que falhou.

Os testes de cada parte:

```sh
# A API. Sobe um SQL Server em contêiner.
dotnet test

# O script.
cd capture
python -m pip install --group dev
ruff check . && ruff format --check . && mypy && pytest
```

## Instalar

### A API, no AKS

1. **Imagem.** `docker build --file deploy/Dockerfile --tag <registro>/fund-portfolio-api:<versão> .`

2. **Duas identidades gerenciadas**, sem senha. Cada uma precisa de uma credencial federada para a service account dela:

   | Identidade | Service account | No banco |
   |---|---|---|
   | API | `fund-portfolio-api` | Role `portfolio_writer` |
   | Migração | `fund-portfolio-api-migration` | `db_owner` |

3. **Dois aplicativos no Microsoft Entra ID.** O primeiro representa a API: crie nele o papel `Portfolios.Write`, para aplicativos, e ponha `requestedAccessTokenVersion: 2` no manifesto. Sem isso, o Entra emite [tokens v1.0](https://learn.microsoft.com/en-us/entra/identity-platform/access-tokens), que a API recusa. O segundo é o script: dê a ele esse papel e um segredo.

4. **Banco.** Um administrador cria o usuário da migração:

   ```sql
   create user [<identidade da migração>] from external provider;
   alter role db_owner add member [<identidade da migração>];
   ```

   Se o banco não for um Azure SQL Database, onde isto já vem ligado, ele liga também a leitura por versões. Com ela, uma consulta da tela não espera a gravação nem junta pedaços de duas versões da carteira:

   ```sql
   alter database <banco> set read_committed_snapshot on;
   ```

5. **Chart.** Copie [`values.yaml`](deploy/helm/fund-portfolio-api/values.yaml), preencha o que está marcado como `Required` e o nome da tabela da lista, e instale. Em `audience` vai o id do aplicativo que representa a API. A migração roda antes de cada instalação ou atualização; se ela falhar, nada muda.

   ```sh
   helm upgrade --install fund-portfolio-api deploy/helm/fund-portfolio-api --values <seu arquivo>
   ```

6. **Os outros dois usuários.** A migração acabou de criar as roles:

   ```sql
   create user [<identidade da API>] from external provider;
   alter role portfolio_writer add member [<identidade da API>];

   create user [<identidade de quem alimenta a tela>] from external provider;
   alter role portfolio_reader add member [<identidade de quem alimenta a tela>];
   ```

7. **Endereço.** O chart cria só o Service `fund-portfolio-api`, na porta 80 do cluster. Leve até ele o gateway da empresa, com HTTPS, e libere só a máquina do script. O gateway precisa aceitar corpos de 2 MB: na lista de teste, uma em cada oito carteiras passa de 128 KB, o padrão do [WAF do Application Gateway](https://learn.microsoft.com/en-us/troubleshoot/azure/application-gateway/http-response-codes), e a maior tem 1,1 MB, acima do padrão do [ingress-nginx](https://kubernetes.github.io/ingress-nginx/user-guide/nginx-configuration/configmap/), que é 1 MB.

Se a tabela da lista estiver em outro banco, ou em um schema que não é do `dbo`, dê `select` nela às três identidades: migração, API e tela. No Azure SQL Database, a tabela precisa estar no mesmo banco.

### O script, na máquina que acessa a CVM

1. **Máquina.** Linux ou Windows, com Python 3.11 ou mais novo. Com 551 fundos na lista, o script usou até 2,7 GB de memória e 400 MB de disco. A máquina precisa alcançar `dados.cvm.gov.br`, a API e `login.microsoftonline.com`. O script usa o proxy e os certificados do sistema.

2. **Arquivos.** Copie a pasta `capture`. Nela, copie `settings.example.toml` para `settings.toml` e preencha a tabela `[api]`.

3. **Segredo.** Ponha o do aplicativo na variável de ambiente `API_CLIENT_SECRET`. Ele não vai no arquivo.

4. **Primeira carga.** Rode `python -m fund_capture` à mão, de dentro da pasta `capture`.

5. **Horário.** Agende o mesmo comando para todo dia às 9h, no cron ou no Agendador de Tarefas. Não deixe duas execuções ao mesmo tempo: elas usam a mesma pasta de arquivos.

6. **Alerta.** Crie um para quando a última execução boa, com código 0, tiver mais de dois dias. Ele cobre a que falhou e a que nem começou. É o único necessário: carteira recusada ou oculta não pede ação de ninguém.

## Configuração

A do script fica em `settings.toml`. O [arquivo de exemplo](capture/settings.example.toml) explica cada chave e traz o valor padrão, inclusive dos limites que decidem se uma carteira está liberada. Um nome que o script não conhece é erro, para que um limite com uma letra trocada não seja ignorado.

A da API vem de variáveis de ambiente, com `__` no lugar de `:`. O chart cuida das obrigatórias; as demais entram em `settings`.

| Chave | Padrão | O que é |
|---|---|---|
| `Database:ConnectionString` | | Obrigatória |
| `Authentication:Schemes:Bearer:Authority` | | Obrigatória. Quem emite os tokens |
| `Authentication:Schemes:Bearer:ValidAudiences:0` | | Obrigatória. O aplicativo que representa a API |
| `FundList:Table`, `:CnpjColumn`, `:TickerColumn`, `:NameColumn` | `dbo.FundList`, `Cnpj`, `Ticker`, `FundName` | A tabela da lista. Só a migração lê estas chaves |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | | Coletor do OpenTelemetry. Vazio, desliga |

## Mudar o código

As duas partes são divididas em fatias (vertical slice): cada pasta de `features` ou `Features` tem tudo o que uma parte do trabalho usa. Um teste falha se uma fatia usar código de outra.

**Uma regra nova** entra só no script:

1. Crie a pasta em `capture/fund_capture/features`, com o nome do que ela faz: verbo e substantivo. `release_portfolios` é a menor e serve de modelo.
2. Ponha nela um `handler.py`, com uma função que recebe o que as fatias anteriores montaram e devolve o resultado. A regra fica em módulos que não tocam em rede nem disco.
3. Chame a função em `capture/fund_capture/pipeline.py`, na posição dela.
4. Escreva os testes na mesma pasta em `capture/tests/features`, com um trecho real do arquivo da CVM.
5. Atualize o desenho em [docs/import-flow.md](docs/import-flow.md).

**Um campo novo** passa pelas duas partes:

1. Crie um script SQL com o próximo número em `src/FundPortfolio.Api/Features/MigrateDatabase/Scripts`. Script numerado roda uma vez, então não mude um que já foi para produção. Os que começam com `R` descrevem views e rodam em toda migração: se a tela usa o campo, inclua-o em `R020_PublicViews.sql` e em [docs/view-contract.md](docs/view-contract.md).
2. Inclua o campo em `src/FundPortfolio.Api/Contract` e no SQL de `SavePortfolio` e `ReadPortfolio`.
3. Rode `dotnet test`. O teste do contrato falha e diz que arquivo copiar para `docs/openapi.json`.
4. Inclua o campo em `capture/fund_capture/features/send_portfolios/content.py`. Os testes do script conferem com `docs/openapi.json` tudo o que ele envia.

Instale a API antes do script: ela recusa campo que não conhece.

Código, logs, tabelas e colunas ficam em inglês. Os nomes de coluna da CVM ficam como ela os escreve.

## Fonte e licença dos dados

Fonte: [Portal Dados Abertos da CVM](https://dados.cvm.gov.br), sob a licença [ODbL](https://opendatacommons.org/licenses/odbl/1-0/). Dois pontos dela para levar ao jurídico antes de abrir a tela ao público:

- **Citação (cláusula 4.3).** A tela precisa dizer de onde vêm os dados e sob que licença.
- **Base derivada (4.4 e 4.6).** As tabelas deste projeto são derivadas da base da CVM. O texto indica que mostrá-las em uma tela pública já obriga a oferecer a base ou o método que a gerou.
