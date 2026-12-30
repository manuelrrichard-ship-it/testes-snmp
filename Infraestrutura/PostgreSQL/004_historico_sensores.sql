BEGIN;
CREATE SCHEMA IF NOT EXISTS ngs;
CREATE TABLE IF NOT EXISTS ngs.leituras_sensores (
    sensor_id uuid NOT NULL,
    coletado_em timestamptz NOT NULL,
    origem varchar(256) NOT NULL,
    valor double precision NOT NULL CHECK (valor > '-Infinity'::float8 AND valor < 'Infinity'::float8),
    documento jsonb NOT NULL,
    PRIMARY KEY (sensor_id, coletado_em, origem)
);
CREATE INDEX IF NOT EXISTS leituras_sensores_tempo_idx ON ngs.leituras_sensores (coletado_em);
COMMIT;
