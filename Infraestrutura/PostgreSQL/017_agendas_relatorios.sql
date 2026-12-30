BEGIN;
CREATE TABLE IF NOT EXISTS ngs.agendas_relatorios (
    id uuid PRIMARY KEY,
    revisao bigint NOT NULL CHECK(revisao>0),
    ativo boolean NOT NULL,
    frequencia text NOT NULL CHECK(frequencia IN ('dia','semana','mes')),
    hora_utc integer NOT NULL CHECK(hora_utc BETWEEN 0 AND 23),
    modelo jsonb NOT NULL CHECK(octet_length(modelo::text)<=131072),
    proxima timestamptz NOT NULL,
    tentar_em timestamptz NOT NULL,
    tentativas integer NOT NULL DEFAULT 0 CHECK(tentativas BETWEEN 0 AND 2)
);
CREATE TABLE IF NOT EXISTS ngs.execucoes_relatorios (
    agenda uuid NOT NULL REFERENCES ngs.agendas_relatorios(id) ON DELETE CASCADE,
    revisao bigint NOT NULL,
    instante timestamptz NOT NULL,
    concluido timestamptz NOT NULL DEFAULT clock_timestamp(),
    estado text NOT NULL CHECK(estado IN ('pronto','erro')),
    resultado jsonb CHECK(resultado IS NULL OR octet_length(resultado::text)<=4194304),
    erro text CHECK(erro IS NULL OR length(erro)<=128),
    PRIMARY KEY(agenda,revisao,instante)
);
CREATE INDEX IF NOT EXISTS execucoes_relatorios_retencao ON ngs.execucoes_relatorios(agenda,instante DESC);
REVOKE ALL ON ngs.agendas_relatorios,ngs.execucoes_relatorios FROM PUBLIC,ngs_coletor;
GRANT SELECT,INSERT,UPDATE,DELETE ON ngs.agendas_relatorios,ngs.execucoes_relatorios TO ngs_app;
COMMIT;
