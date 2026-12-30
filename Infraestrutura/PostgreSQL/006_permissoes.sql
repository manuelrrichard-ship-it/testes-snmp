BEGIN;
GRANT USAGE ON SCHEMA ngs TO ngs_app;
GRANT SELECT, INSERT, UPDATE ON ngs.incidentes_aplicacao, ngs.cadastro_noc TO ngs_app;
GRANT SELECT, INSERT, DELETE ON ngs.leituras_sensores TO ngs_app;
COMMIT;
