# Como ler as carteiras

Para quem faz a tela. As carteiras ficam em duas tabelas do SQL Server:

| Tabela | Uma linha por |
|---|---|
| `portfolio.Portfolio` | Fundo e mês |
| `portfolio.Holding` | Ativo da carteira, com os fundos de dentro já abertos |

A API da tela lê as duas direto no banco, com um usuário da role `portfolio_reader`, que só lê. Ela não chama a API de cadastro deste projeto.

As tabelas têm só os dados da carteira. Que mês mostrar, por quanto tempo e com que texto é decisão do código da tela. [A última parte](#o-que-fica-no-código-da-tela) diz o que ele precisa tratar.

Só entra carteira que pode ir à tela. Ficam de fora a que a gestora oculta em mais de 20%, a que não soma 100%, a que usa preços de outro mês e a que repete a do mês anterior. O motivo de cada uma está no log do script, e não no banco.

## `portfolio.Portfolio`

| Coluna | Tipo | O que é |
|---|---|---|
| `Cnpj` | `char(14)` | CNPJ sem pontuação. É texto: desde julho de 2026 ele pode ter letras |
| `ReferenceDate` | `date` | **A data da carteira**, sempre o último dia de um mês |
| `FundName` | `nvarchar(250)` | O nome na CVM, com a parte jurídica. Para a tela, prefira o do seu cadastro |
| `NetAssetValue` | `decimal(19,2)` | Patrimônio líquido em reais, naquele dia |
| `HiddenPercentage` | `decimal(19,6)` | **Quanto do patrimônio a gestora oculta.** Quase sempre 0 e, com o limite padrão do script, nunca mais de 20. Não está entre os ativos |
| `HiddenUntil` | `date` | Até que dia ela oculta. Nulo quando nada está oculto |
| `ContentHash` | `char(64)` | Diz ao script se algo mudou. A tela não precisa dele |
| `UpdatedAt` | `datetime2(3)` | Quando o script gravou a carteira, em UTC. Não é a data dela |

## `portfolio.Holding`

| Coluna | Tipo | O que é |
|---|---|---|
| `Cnpj`, `ReferenceDate` | | A carteira a que o ativo pertence |
| `SortOrder` | `int` | Ordem na tela, a partir de 1: os ativos do maior para o menor, depois as obrigações e por fim os derivativos |
| `HoldingKind` | `varchar(10)` | `Asset` soma, `Liability` subtrai e `Derivative` fica fora da soma: é futuro, ou swap declarado pelo valor do contrato |
| `AssetType` | `varchar(20)` | Veja a tabela abaixo |
| `AssetCode` | `varchar(60)` | Código de negociação, como `PETR4`, `RENTA5` ou `IAU`. No título público, o código Selic |
| `Isin` | `varchar(12)` | Quando algum fundo o informa |
| `AssetName` | `nvarchar(250)` | **Linha principal**, como "Banco do Brasil" ou "Tesouro Selic 01/09/2028" |
| `AssetDescription` | `nvarchar(250)` | **Linha de apoio**, como "BBAS3, ação ordinária" ou "LFT". Pode ser nula |
| `Issuer` | `nvarchar(150)` | Quem emitiu. Some por ela para juntar as debêntures e ações da mesma empresa |
| `Sector` | `nvarchar(100)` | Setor da empresa na CVM. Só em ação, unit e recibo de subscrição |
| `MaturityDate` | `date` | Vencimento, quando há |
| `Country` | `nvarchar(60)` | Só nos ativos no exterior |
| `HeldFundCnpj` | `char(14)` | O fundo ou ETF por trás da cota. Se ele também estiver na prateleira, leve o usuário à página dele |
| `Quantity` | `decimal(28,8)` | No futuro, o número de contratos. Nula quando parte do ativo vem de um fundo de dentro, ou quando não bate com o preço dos outros fundos |
| `MarketValue` | `decimal(19,2)` | Em reais, naquele dia. Negativo nas obrigações |
| `Weight` | `decimal(19,6)` | Percentual do patrimônio, de 0 a 100. Negativo nas obrigações, nulo nos derivativos |

| `AssetType` | O que é |
|---|---|
| `Stock`, `Unit`, `Bdr`, `SubscriptionRight` | Ação, unit, BDR, recibo ou bônus de subscrição |
| `Etf`, `Fund` | Cota de ETF brasileiro; cota de outro fundo, inclusive FII |
| `Foreign` | Ativo no exterior, inclusive ETF |
| `GovernmentBond`, `Repo` | Título público; operação compromissada |
| `Debenture`, `BankDeposit`, `PrivateCredit` | Debênture; CDB, letra financeira e outros títulos de banco; CRI, CRA, nota comercial e o resto do crédito |
| `Option`, `Future`, `Swap`, `Forward` | Opção, futuro, swap, termo |
| `Cash` | Caixa e valores a liquidar |
| `Other` | O que a gestora lançou como "outros" |

Além de abrir os fundos, o script muda duas coisas no que a gestora declarou:

- **Uma linha de caixa.** Dinheiro em conta, valores a receber, valores a pagar e outras obrigações viram "Caixa e valores a liquidar". Um ETF que vendeu ações no último dia do mês e comprou outras tem, por dois dias, 29% a receber e 29% a pagar. Separadas, as linhas assustam; juntas, dão 0,7%.
- **Futuro sem peso.** O arquivo traz o ajuste do dia, que o OURO11 declara como obrigação de 0,16%. O ajuste entra na linha de caixa, e o contrato aparece sem peso.

## Consultas

A carteira mais nova de um fundo, com as dez maiores posições:

```sql
select p.ReferenceDate, p.NetAssetValue, p.HiddenPercentage, p.HiddenUntil,
       h.SortOrder, h.AssetName, h.AssetDescription, h.AssetType, h.Weight, h.HeldFundCnpj
from portfolio.Portfolio as p
join portfolio.Holding as h on h.Cnpj = p.Cnpj and h.ReferenceDate = p.ReferenceDate
where p.Cnpj = '10406511000161'
  and p.ReferenceDate = (select max(ReferenceDate) from portfolio.Portfolio where Cnpj = '10406511000161')
  and h.SortOrder <= 10
order by h.SortOrder;
```

Leia a data e os ativos na mesma consulta. Em duas, o script pode trocar a carteira entre uma e outra.

Quanto dela a lista não detalha:

```sql
select p.HiddenPercentage, 100 - p.HiddenPercentage - sum(h.Weight) as UndetailedPercentage
from portfolio.Portfolio as p
join portfolio.Holding as h on h.Cnpj = p.Cnpj and h.ReferenceDate = p.ReferenceDate
where p.Cnpj = '10406511000161'
  and p.ReferenceDate = (select max(ReferenceDate) from portfolio.Portfolio where Cnpj = '10406511000161')
group by p.HiddenPercentage;
```

Peso por empresa. Para somar por setor, troque `Issuer` por `Sector`:

```sql
select Issuer, count(*) as Assets, sum(Weight) as Weight
from portfolio.Holding
where Cnpj = '10406511000161'
  and ReferenceDate = (select max(ReferenceDate) from portfolio.Portfolio where Cnpj = '10406511000161')
  and Issuer is not null
group by Issuer
order by Weight desc;
```

A data da carteira de cada fundo, para a prateleira:

```sql
select Cnpj, max(ReferenceDate) as ReferenceDate
from portfolio.Portfolio
group by Cnpj;
```

Passe o CNPJ como `char(14)`, o tipo da coluna. Se a sua API o passar como `nvarchar`, o SQL Server converte a coluna e pode deixar de usar o índice.

## O que fica no código da tela

### A data

- **Mostre a data inteira, junto do título da lista**, em todo fundo: "Carteira de 30/09/2026". É o `ReferenceDate`. A carteira nunca é a de hoje: a CVM publica uma por mês, e a gestora pode ocultar as mais novas.
- **Decida até quando uma carteira antiga serve.** Nada sai da tabela por idade. Há gestora que oculta cada carteira de ETF por 90 dias, e as de outros fundos, por 180. Sugestão: mostre a de ETF até o fim do quinto mês depois dela, e a dos outros fundos até o fim do oitavo. A do BNKS11, de 30/09/2026, sairia da tela depois de 28/02/2027.
- **Aceite que a data volte.** Se a gestora oculta uma carteira já gravada, ou a troca por outra com erro, o script a apaga, e a mais nova passa a ser a do mês anterior.
- **Renove o cache todo dia**, depois da execução do script. Uma carteira corrigida ou apagada não pode continuar na tela.
- **Trate os valores em reais como daquela data.** O SPUB11 aparece com os R$ 13,7 milhões de julho e em novembro tinha R$ 0,5 milhão. O que explica o fundo é o peso.

### O que está oculto

- **Mostre `HiddenPercentage` em uma linha própria:** "Oculto pela gestora até 28/02/2027: 11,29%". Se `HiddenUntil` já passou, tire a data: a parte oculta entra quando a CVM refizer o arquivo. Se o valor for negativo, o que está oculto são obrigações. É raro e pequeno, até 0,05% nos dados de 2026: some ao "não detalhado".
- **Mostre o resto como "não detalhado".** É o que falta para 100 depois dos pesos e da parte oculta. Fica abaixo de 0,5 em 98% das carteiras e pode chegar a 5, para mais ou para menos. Não refaça os pesos para fechar a conta.
- **Quando não há nenhuma linha do fundo**, escreva "Carteira não disponível". Ele pode estar oculto em todos os meses, ter entrado hoje na lista ou ser um FII, que a CVM publica em outro lugar. Também pode estar na lista com o CNPJ do fundo no lugar do CNPJ da classe.

### A lista

- **Pagine.** Na lista de teste, metade dos fundos tem menos de 30 linhas, e alguns passam de 4 mil.
- **Não mostre peso em derivativo.** O arquivo da CVM não diz o tamanho da posição. Escreva só o nome e o vencimento.
- **Mostre só os fundos da sua prateleira.** Tirar um CNPJ da lista não apaga o que já foi gravado.
- **No ETF, leve o usuário à página do próprio ETF**, onde a CVM obriga a manter a carteira do dia. O endereço não está nos arquivos da CVM: ele precisa vir do seu cadastro.
- **Cite a fonte e a licença**, como a licença exige: "Fonte: Portal Dados Abertos da CVM, sob licença ODbL".

### Quando a lista não explica o fundo

Em alguns fundos, mostrar só a lista engana. Teste nesta ordem:

| O que há na carteira | Como reconhecer | O que a tela pode dizer |
|---|---|---|
| Ativos sem nome, como no AURO11, em que a gestora escreveu "82" no lugar do nome | `UnnamedWeight` acima de 20 | "A gestora não informou à CVM quais são os ativos". Não mostre a lista |
| Contratos futuros, que não têm peso. O dinheiro fica em Tesouro Selic e operação compromissada, como garantia. O OURO11 é todo assim; o BITC11, uns 40% | Em ETF, `OwnFutures` acima de 0 e `GuaranteeWeight` de 15 ou mais. Nos outros fundos, `Futures` acima de 0 e `GuaranteeWeight` de 80 ou mais | "Este ETF usa contratos futuros, que não têm peso na lista. O Tesouro Selic e a operação compromissada são a garantia deles", e o nome dos futuros |
| Um ativo só, como no IVVB11, que compra um ETF nos Estados Unidos | `LargestWeight` de 90 ou mais | "Este ETF investe em iShares Core SP500", com o nome que está em `SortOrder = 1`. Alguns nomes não dizem nada ao cliente, como "CME Ind USD" no QBTC11: nesses, use a descrição do ETF no seu cadastro |

Os números saem de uma consulta:

```sql
select max(case when SortOrder = 1 then Weight end) as LargestWeight,
       sum(case when AssetType = 'Repo' or AssetCode = '210100' then Weight else 0 end) as GuaranteeWeight,
       sum(case when AssetType = 'Future' then 1 else 0 end) as Futures,
       sum(case when AssetType = 'Future' and Quantity is not null then 1 else 0 end) as OwnFutures,
       sum(case when AssetName like N'%não identificad%' or AssetDescription like N'%não informado%' then Weight else 0 end) as UnnamedWeight
from portfolio.Holding
where Cnpj = '10406511000161'
  and ReferenceDate = (select max(ReferenceDate) from portfolio.Portfolio where Cnpj = '10406511000161');
```
