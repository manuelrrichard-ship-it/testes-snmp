BEGIN;
CREATE SCHEMA IF NOT EXISTS ngs;
CREATE TABLE IF NOT EXISTS ngs.incidentes_aplicacao (
    id uuid PRIMARY KEY,
    chave_correlacao text NOT NULL CHECK(length(chave_correlacao) BETWEEN 1 AND 512),
    estado integer NOT NULL CHECK(estado BETWEEN 0 AND 4),
    versao bigint NOT NULL CHECK(versao >= 1),
    atualizado_em timestamptz NOT NULL,
    documento jsonb NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS incidentes_aplicacao_ativos_uq
    ON ngs.incidentes_aplicacao(chave_correlacao)
    WHERE estado NOT IN (3, 4);
CREATE INDEX IF NOT EXISTS incidentes_aplicacao_ordenacao_idx
    ON ngs.incidentes_aplicacao(atualizado_em DESC);
COMMIT;
