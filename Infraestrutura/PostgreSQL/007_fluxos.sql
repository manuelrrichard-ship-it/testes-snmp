BEGIN;
CREATE TABLE IF NOT EXISTS ngs.fluxos_minuto (
    minuto timestamptz NOT NULL CHECK (date_trunc('minute', minuto) = minuto),
    sessao uuid NOT NULL,
    registros bigint NOT NULL CHECK (registros > 0),
    bytes numeric(28,0) NOT NULL CHECK (bytes >= 0),
    tcp numeric(28,0) NOT NULL CHECK (tcp >= 0),
    udp numeric(28,0) NOT NULL CHECK (udp >= 0 AND tcp + udp <= bytes),
    ipv6 numeric(28,0) NOT NULL CHECK (ipv6 BETWEEN 0 AND bytes),
    amostrados bigint NOT NULL CHECK (amostrados BETWEEN 0 AND registros),
    PRIMARY KEY (minuto, sessao)
);
GRANT SELECT, INSERT, UPDATE, DELETE ON ngs.fluxos_minuto TO ngs_app;
COMMIT;
