BEGIN;
DO $$
BEGIN
    IF left(current_database(), 9) <> 'ngs_test_' THEN
        RAISE EXCEPTION 'Execute apenas em um banco ngs_test_ descartável';
    END IF;
END $$;
CREATE ROLE ngs_pop_teste_leste NOLOGIN;
CREATE ROLE ngs_leitor_teste_leste NOLOGIN;
GRANT ngs_coletor TO ngs_pop_teste_leste;
GRANT ngs_painel TO ngs_leitor_teste_leste;
INSERT INTO ngs.ciclos_pop(pop,no,intervalo,leituras) VALUES('teste_oeste','oeste',60,'[{}]');
SET LOCAL ROLE ngs_pop_teste_leste;
INSERT INTO ngs.ciclos_pop(pop,no,intervalo,leituras) VALUES('teste_leste','leste',60,'[{}]');
DO $$
BEGIN
    IF (SELECT count(*) FROM ngs.ciclos_pop) <> 1 OR has_table_privilege(current_user,'ngs.cadastro_noc','SELECT') THEN
        RAISE EXCEPTION 'Coletor com acesso excessivo';
    END IF;
    BEGIN
        INSERT INTO ngs.ciclos_pop(pop,no,intervalo,leituras) VALUES('teste_oeste','leste',60,'[{}]');
        RAISE EXCEPTION 'Coletor gravou em outro POP';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
END $$;
RESET ROLE;
SET LOCAL ROLE ngs_leitor_teste_leste;
DO $$
BEGIN
    IF (SELECT count(*) FROM ngs.ciclos_pop) <> 1 OR (SELECT pop FROM ngs.ciclos_pop) <> 'teste_leste'
        OR has_any_column_privilege(current_user,'ngs.ciclos_pop','INSERT,UPDATE')
        OR has_table_privilege(current_user,'ngs.ciclos_pop','DELETE')
        OR has_table_privilege(current_user,'ngs.cadastro_noc','SELECT') THEN
        RAISE EXCEPTION 'Leitor com acesso excessivo';
    END IF;
END $$;
ROLLBACK;
