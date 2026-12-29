# Trechos reais dos arquivos da CVM

Linhas copiadas dos arquivos públicos de [dados.cvm.gov.br](https://dados.cvm.gov.br), baixados em 25/12/2026. Fonte: CVM, licença [ODbL](https://opendatacommons.org/licenses/odbl/).

| Pasta | Original | O que ficou |
|---|---|---|
| `cda_fi_202611` | `cda_fi_202611.zip` | Todas as linhas de seis fundos: BOVA11, IVVB11, um ETF de cinco LFTs, um ETF de debêntures, um fundo com 99,5% em um Master e o Master. Dos demais fundos, uma linha para cada ação, debênture e título público desses seis, e as duas linhas de BPAC11 de um sétimo ETF, que o lança como "Outros" |
| `cad_cia_aberta.csv` | `cad_cia_aberta.csv` | As companhias por trás desses ativos, com as colunas de endereço, telefone e responsáveis vazias |
| `fca_cia_aberta_2026` | `fca_cia_aberta_2026.zip` | Dados gerais e códigos de negociação das mesmas companhias |
| `fre_cia_aberta_2026` | `fre_cia_aberta_2026.zip` | A descrição das debêntures que aparecem nesses fundos |

Os testes compactam as pastas na hora, com `cda_excerpt.py` e `company_excerpt.py`, em `tests/support`.
