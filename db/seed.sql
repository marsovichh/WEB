-- Справочные данные для города Казани. Скрипт можно выполнять повторно.
INSERT INTO service_zones(name,city) VALUES ('Общий участок Казани','Казань')
ON CONFLICT DO NOTHING;

INSERT INTO request_types(id,code,name) VALUES
 (1,'Scheduled','Плановое техническое обслуживание'),
 (2,'Repair','Ремонт')
ON CONFLICT (id) DO UPDATE SET code=EXCLUDED.code,name=EXCLUDED.name;

INSERT INTO fault_types(code,name,request_type_id,standard_repair_minutes) VALUES
 ('SOFTWARE_FAILURE','Сбой программного обеспечения',2,30),
 ('PROCESSING_CONNECTION','Проблема связи с процессинговым центром',2,40),
 ('DISPLAY_KEYBOARD','Неисправность дисплея или клавиатуры',2,45),
 ('CARD_READER','Неисправность картридера',2,60),
 ('POWER_FAILURE','Сбой электропитания',2,60),
 ('CASH_DISPENSER','Неисправность диспенсера',2,120),
 ('CASH_JAM','Замятие банкнот',2,45),
 ('SCHEDULED_MAINTENANCE','Плановое техническое обслуживание',1,90)
ON CONFLICT (code) DO UPDATE SET
 name=EXCLUDED.name,request_type_id=EXCLUDED.request_type_id,
 standard_repair_minutes=EXCLUDED.standard_repair_minutes,is_active=TRUE;
