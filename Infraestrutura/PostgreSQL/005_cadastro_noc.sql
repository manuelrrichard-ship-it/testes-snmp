BEGIN;
CREATE SCHEMA IF NOT EXISTS ngs;
CREATE TABLE IF NOT EXISTS ngs.cadastro_noc (
    id smallint PRIMARY KEY CHECK (id = 1),
    versao bigint NOT NULL CHECK (versao > 0),
    atualizado_em timestamptz NOT NULL DEFAULT now(),
    inventario jsonb NOT NULL CHECK (
        jsonb_typeof(inventario) = 'array' AND jsonb_array_length(inventario) <= 2000
        AND NOT jsonb_path_exists(inventario, '$[*] ? (exists(@.Community) || exists(@.SnmpV3AuthenticationPassword) || exists(@.SnmpV3PrivacyPassword))')
    ),
    topologia jsonb NOT NULL CHECK (
        jsonb_typeof(topologia) = 'object' AND topologia ?& ARRAY['Pontos','Enlaces','Sondas']
        AND jsonb_typeof(topologia->'Pontos') = 'array' AND jsonb_array_length(topologia->'Pontos') <= 4096
        AND jsonb_typeof(topologia->'Enlaces') = 'array' AND jsonb_array_length(topologia->'Enlaces') <= 8192
        AND jsonb_typeof(topologia->'Sondas') = 'array' AND jsonb_array_length(topologia->'Sondas') <= 2048
    )
);
CREATE INDEX IF NOT EXISTS incidentes_aplicacao_eventos_idx
    ON ngs.incidentes_aplicacao USING gin ((documento->'eventosRelacionados') jsonb_path_ops);
COMMIT;
