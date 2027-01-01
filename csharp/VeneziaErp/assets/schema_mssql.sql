IF OBJECT_ID(N'account_nodes', N'U') IS NULL
CREATE TABLE account_nodes (
	id INTEGER NOT NULL IDENTITY, 
	name NVARCHAR(120) NOT NULL, 
	kind NVARCHAR(10) NOT NULL, 
	parent_id INTEGER NULL, 
	active BIT NOT NULL, 
	sort INTEGER NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(parent_id) REFERENCES account_nodes (id)
);

--GO--

IF OBJECT_ID(N'archive_deliveries', N'U') IS NULL
CREATE TABLE archive_deliveries (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(40) NOT NULL, 
	ref NVARCHAR(40) NOT NULL, 
	customer NVARCHAR(200) NOT NULL, 
	governorate NVARCHAR(60) NOT NULL, 
	date DATETIME NULL, 
	boxes FLOAT NOT NULL, 
	meters FLOAT NOT NULL, 
	before_tax FLOAT NOT NULL, 
	total FLOAT NOT NULL, 
	exit_status NVARCHAR(30) NOT NULL, 
	responsible NVARCHAR(100) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'audit_log', N'U') IS NULL
CREATE TABLE audit_log (
	id INTEGER NOT NULL IDENTITY, 
	at DATETIME NOT NULL, 
	username NVARCHAR(60) NOT NULL, 
	action NVARCHAR(80) NOT NULL, 
	target NVARCHAR(200) NOT NULL, 
	details NVARCHAR(600) NOT NULL, 
	result NVARCHAR(20) NOT NULL, 
	computer NVARCHAR(120) NOT NULL, 
	ip NVARCHAR(60) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'bank_moves', N'U') IS NULL
CREATE TABLE bank_moves (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	bank NVARCHAR(120) NOT NULL, 
	direction NVARCHAR(10) NOT NULL, 
	amount FLOAT NOT NULL, 
	account_no NVARCHAR(60) NOT NULL, 
	ref NVARCHAR(60) NOT NULL, 
	cash_move_number NVARCHAR(30) NOT NULL, 
	notes NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'cash_moves', N'U') IS NULL
CREATE TABLE cash_moves (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	direction NVARCHAR(10) NOT NULL, 
	amount FLOAT NOT NULL, 
	reason NVARCHAR(120) NOT NULL, 
	account NVARCHAR(160) NOT NULL, 
	ref NVARCHAR(60) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'contractors', N'U') IS NULL
CREATE TABLE contractors (
	id INTEGER NOT NULL IDENTITY, 
	name NVARCHAR(160) NOT NULL, 
	national_id NVARCHAR(40) NOT NULL, 
	phone NVARCHAR(60) NOT NULL, 
	job NVARCHAR(120) NOT NULL, 
	party NVARCHAR(160) NOT NULL, 
	active BIT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'cost_bom', N'U') IS NULL
CREATE TABLE cost_bom (
	id INTEGER NOT NULL IDENTITY, 
	size NVARCHAR(30) NOT NULL, 
	carton_item NVARCHAR(200) NOT NULL, 
	carton_price FLOAT NOT NULL, 
	carton_meters FLOAT NOT NULL, 
	cartons_per_pallet FLOAT NOT NULL, 
	pallet_price FLOAT NOT NULL, 
	waste_pct FLOAT NOT NULL, 
	notes NVARCHAR(200) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'cost_items', N'U') IS NULL
CREATE TABLE cost_items (
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	grp NVARCHAR(80) NOT NULL, 
	section NVARCHAR(30) NOT NULL, 
	unit NVARCHAR(20) NOT NULL, 
	opening_qty FLOAT NOT NULL, 
	opening_price FLOAT NOT NULL, 
	balance FLOAT NOT NULL, 
	avg_price FLOAT NOT NULL, 
	active BIT NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'custodies', N'U') IS NULL
CREATE TABLE custodies (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(40) NOT NULL, 
	date DATETIME NOT NULL, 
	recipient NVARCHAR(160) NOT NULL, 
	recipient_type NVARCHAR(60) NOT NULL, 
	role NVARCHAR(80) NOT NULL, 
	item_desc NVARCHAR(200) NOT NULL, 
	count INTEGER NOT NULL, 
	status NVARCHAR(30) NOT NULL, 
	serial NVARCHAR(80) NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'customers', N'U') IS NULL
CREATE TABLE customers (
	id INTEGER NOT NULL IDENTITY, 
	name NVARCHAR(200) NOT NULL, 
	tax_id NVARCHAR(40) NOT NULL, 
	receiver_type NVARCHAR(2) NOT NULL, 
	extra NTEXT NOT NULL, 
	governorate NVARCHAR(60) NOT NULL, 
	address NVARCHAR(300) NOT NULL, 
	phone NVARCHAR(60) NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	active BIT NOT NULL, 
	credit_limit FLOAT NOT NULL, 
	nickname NVARCHAR(120) NOT NULL, 
	old_code NVARCHAR(30) NOT NULL, 
	since NVARCHAR(10) NOT NULL, 
	kind NVARCHAR(10) NOT NULL, 
	country NVARCHAR(60) NOT NULL, 
	country_code NVARCHAR(4) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'design_cards', N'U') IS NULL
CREATE TABLE design_cards (
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(60) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	size NVARCHAR(30) NOT NULL, 
	machine NVARCHAR(20) NOT NULL, 
	total_grmq FLOAT NOT NULL, 
	colors NTEXT NOT NULL, 
	ink_cost_m2 FLOAT NOT NULL, 
	active BIT NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'employees', N'U') IS NULL
CREATE TABLE employees (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(20) NOT NULL, 
	name NVARCHAR(160) NOT NULL, 
	factory NVARCHAR(60) NOT NULL, 
	form_emp NVARCHAR(120) NOT NULL, 
	sub_form_emp NVARCHAR(160) NOT NULL, 
	job NVARCHAR(120) NOT NULL, 
	hire_date DATETIME NULL, 
	hire_date_old DATETIME NULL, 
	leave_date DATETIME NULL, 
	national_id NVARCHAR(20) NOT NULL, 
	insurance_no NVARCHAR(20) NOT NULL, 
	insurance_job NVARCHAR(160) NOT NULL, 
	insurance_date DATETIME NULL, 
	education NVARCHAR(80) NOT NULL, 
	marital NVARCHAR(30) NOT NULL, 
	address NVARCHAR(250) NOT NULL, 
	box_no NVARCHAR(20) NOT NULL, 
	phone NVARCHAR(60) NOT NULL, 
	mobile NVARCHAR(30) NOT NULL, 
	specialty NVARCHAR(120) NOT NULL, 
	card_code NVARCHAR(30) NOT NULL, 
	contract NVARCHAR(10) NOT NULL, 
	contract_end DATETIME NULL, 
	shift NVARCHAR(30) NOT NULL, 
	status NVARCHAR(14) NOT NULL, 
	status_note NVARCHAR(200) NOT NULL, 
	photo NVARCHAR(250) NOT NULL, 
	managers_gate BIT NOT NULL, 
	leave_blocked BIT NOT NULL, 
	pay_method NVARCHAR(10) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'equipment', N'U') IS NULL
CREATE TABLE equipment (
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(160) NOT NULL, 
	etype NVARCHAR(80) NOT NULL, 
	factory NVARCHAR(80) NOT NULL, 
	active BIT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'eta_send_log', N'U') IS NULL
CREATE TABLE eta_send_log (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(60) NOT NULL, 
	kind NVARCHAR(12) NOT NULL, 
	env NVARCHAR(10) NOT NULL, 
	status NVARCHAR(20) NOT NULL, 
	total FLOAT NOT NULL, 
	source NVARCHAR(10) NOT NULL, 
	sent_at DATETIME NOT NULL, 
	day DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'exchange_rates', N'U') IS NULL
CREATE TABLE exchange_rates (
	id INTEGER NOT NULL IDENTITY, 
	currency NVARCHAR(3) NOT NULL, 
	rate FLOAT NOT NULL, 
	date DATETIME NOT NULL, 
	[by] NVARCHAR(60) NOT NULL, 
	at DATETIME NOT NULL, 
	source NVARCHAR(30) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'expenses', N'U') IS NULL
CREATE TABLE expenses (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	category NVARCHAR(60) NOT NULL, 
	amount FLOAT NOT NULL, 
	method NVARCHAR(20) NOT NULL, 
	account NVARCHAR(160) NOT NULL, 
	ref NVARCHAR(60) NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	cancel_reason NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	approved BIT NOT NULL, 
	approved_by NVARCHAR(60) NOT NULL, 
	approved_at DATETIME NULL, 
	print_count INTEGER NOT NULL, 
	deleted BIT NOT NULL, 
	deleted_by NVARCHAR(60) NOT NULL, 
	deleted_at DATETIME NULL, 
	delete_reason NVARCHAR(200) NOT NULL, 
	edit_unlocked BIT NOT NULL, 
	edit_unlocked_by NVARCHAR(60) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'export_price_rules', N'U') IS NULL
CREATE TABLE export_price_rules (
	id INTEGER NOT NULL IDENTITY, 
	sizes NVARCHAR(80) NOT NULL, 
	spec NVARCHAR(20) NOT NULL, 
	label NVARCHAR(120) NOT NULL, 
	first FLOAT NOT NULL, 
	second FLOAT NOT NULL, 
	sort_order INTEGER NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'fixed_assets', N'U') IS NULL
CREATE TABLE fixed_assets (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	name NVARCHAR(160) NOT NULL, 
	category NVARCHAR(80) NOT NULL, 
	cost FLOAT NOT NULL, 
	salvage FLOAT NOT NULL, 
	life_years INTEGER NOT NULL, 
	purchase_date DATETIME NOT NULL, 
	method NVARCHAR(20) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'import_log', N'U') IS NULL
CREATE TABLE import_log (
	id INTEGER NOT NULL IDENTITY, 
	at DATETIME NOT NULL, 
	username NVARCHAR(60) NOT NULL, 
	page NVARCHAR(120) NOT NULL, 
	file_name NVARCHAR(300) NOT NULL, 
	added INTEGER NOT NULL, 
	updated INTEGER NOT NULL, 
	computer NVARCHAR(120) NOT NULL, 
	win_user NVARCHAR(120) NOT NULL, 
	ip NVARCHAR(60) NOT NULL, 
	result NVARCHAR(30) NOT NULL, 
	note NVARCHAR(400) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'income_fields', N'U') IS NULL
CREATE TABLE income_fields (
	id INTEGER NOT NULL IDENTITY, 
	[key] NVARCHAR(60) NOT NULL, 
	label NVARCHAR(100) NOT NULL, 
	grp NVARCHAR(16) NOT NULL, 
	ord INTEGER NOT NULL, 
	active BIT NOT NULL, 
	builtin BIT NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'items', N'U') IS NULL
CREATE TABLE items (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(40) NOT NULL, 
	gs1 NVARCHAR(20) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	size NVARCHAR(30) NOT NULL, 
	category NVARCHAR(60) NOT NULL, 
	kind NVARCHAR(30) NOT NULL, 
	sorting NVARCHAR(20) NOT NULL, 
	pricing_spec NVARCHAR(80) NOT NULL, 
	color NVARCHAR(60) NOT NULL, 
	tiles_per_box FLOAT NOT NULL, 
	meters_per_box FLOAT NOT NULL, 
	price FLOAT NOT NULL, 
	active BIT NOT NULL, 
	added_at NVARCHAR(20) NOT NULL, 
	price_usd FLOAT NOT NULL, 
	min_stock FLOAT NOT NULL, 
	cost FLOAT NOT NULL, 
	barcode NVARCHAR(40) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'journal_entries', N'U') IS NULL
CREATE TABLE journal_entries (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	description NVARCHAR(300) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	cancel_reason NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'postal_letters', N'U') IS NULL
CREATE TABLE postal_letters (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	to_name NVARCHAR(160) NOT NULL, 
	governorate NVARCHAR(60) NOT NULL, 
	gov_no NVARCHAR(10) NOT NULL, 
	address NVARCHAR(250) NOT NULL, 
	phone NVARCHAR(40) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'production_runs', N'U') IS NULL
CREATE TABLE production_runs (
	id INTEGER NOT NULL IDENTITY, 
	date DATETIME NOT NULL, 
	line NVARCHAR(30) NOT NULL, 
	design NVARCHAR(60) NOT NULL, 
	size NVARCHAR(30) NOT NULL, 
	first FLOAT NOT NULL, 
	second FLOAT NOT NULL, 
	commercial FLOAT NOT NULL, 
	fourth FLOAT NOT NULL, 
	notes NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'recipes', N'U') IS NULL
CREATE TABLE recipes (
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(160) NOT NULL, 
	kind NVARCHAR(30) NOT NULL, 
	components NTEXT NOT NULL, 
	notes NVARCHAR(200) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'routing_lines', N'U') IS NULL
CREATE TABLE routing_lines (
	id INTEGER NOT NULL IDENTITY, 
	doc_type NVARCHAR(12) NOT NULL, 
	doc_id INTEGER NOT NULL, 
	main_account NVARCHAR(160) NOT NULL, 
	sub_account NVARCHAR(160) NOT NULL, 
	amount FLOAT NOT NULL, 
	discount FLOAT NOT NULL, 
	net FLOAT NOT NULL, 
	notes NVARCHAR(200) NOT NULL, 
	est_notes NVARCHAR(200) NOT NULL, 
	sort INTEGER NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'settings', N'U') IS NULL
CREATE TABLE settings (
	[key] NVARCHAR(80) NOT NULL, 
	value NVARCHAR(max) NOT NULL, 
	PRIMARY KEY ([key])
);

--GO--

IF OBJECT_ID(N'spare_parts', N'U') IS NULL
CREATE TABLE spare_parts (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	unit NVARCHAR(20) NOT NULL, 
	category NVARCHAR(60) NOT NULL, 
	location NVARCHAR(60) NOT NULL, 
	min_stock FLOAT NOT NULL, 
	cost FLOAT NOT NULL, 
	opening FLOAT NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	active BIT NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'spare_suppliers', N'U') IS NULL
CREATE TABLE spare_suppliers (
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(160) NOT NULL, 
	phone NVARCHAR(60) NOT NULL, 
	note NVARCHAR(200) NOT NULL, 
	active BIT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'stations', N'U') IS NULL
CREATE TABLE stations (
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(80) NOT NULL, 
	factory NVARCHAR(60) NOT NULL, 
	active BIT NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'suppliers', N'U') IS NULL
CREATE TABLE suppliers (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	code NVARCHAR(30) NOT NULL, 
	name NVARCHAR(160) NOT NULL, 
	phone NVARCHAR(60) NOT NULL, 
	contact NVARCHAR(100) NOT NULL, 
	tax_id NVARCHAR(30) NOT NULL, 
	reg_no NVARCHAR(30) NOT NULL, 
	category NVARCHAR(30) NOT NULL, 
	activity NVARCHAR(120) NOT NULL, 
	governorate NVARCHAR(60) NOT NULL, 
	address NVARCHAR(200) NOT NULL, 
	opening FLOAT NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	active BIT NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'users', N'U') IS NULL
CREATE TABLE users (
	id INTEGER NOT NULL IDENTITY, 
	username NVARCHAR(60) NOT NULL, 
	full_name NVARCHAR(120) NOT NULL, 
	pw_hash NVARCHAR(200) NOT NULL, 
	is_admin BIT NOT NULL, 
	perms NVARCHAR(max) NOT NULL, 
	screen_perms NVARCHAR(max) NOT NULL, 
	active BIT NOT NULL, 
	created_at DATETIME NOT NULL, 
	review_shifts NVARCHAR(10) NOT NULL, 
	email NVARCHAR(120) NOT NULL, 
	job_title NVARCHAR(120) NOT NULL, 
	inv_scope NVARCHAR(10) NOT NULL, 
	photo NVARCHAR(max) NOT NULL, 
	PRIMARY KEY (id), 
	UNIQUE (username)
);

--GO--

IF OBJECT_ID(N'warehouses', N'U') IS NULL
CREATE TABLE warehouses (
	id INTEGER NOT NULL IDENTITY, 
	name NVARCHAR(120) NOT NULL, 
	active BIT NOT NULL, 
	kind NVARCHAR(20) NOT NULL, 
	sort INTEGER NOT NULL, 
	PRIMARY KEY (id), 
	UNIQUE (name)
);

--GO--

IF OBJECT_ID(N'withhold_lines', N'U') IS NULL
CREATE TABLE withhold_lines (
	id INTEGER NOT NULL IDENTITY, 
	period NVARCHAR(12) NOT NULL, 
	date DATETIME NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	tax_no NVARCHAR(30) NOT NULL, 
	deal_type NVARCHAR(40) NOT NULL, 
	base FLOAT NOT NULL, 
	rate FLOAT NOT NULL, 
	amount FLOAT NOT NULL, 
	ref NVARCHAR(60) NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	cancel_reason NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'card_swipes', N'U') IS NULL
CREATE TABLE card_swipes (
	id INTEGER NOT NULL IDENTITY, 
	card_code NVARCHAR(30) NOT NULL, 
	employee_id INTEGER NULL, 
	station NVARCHAR(40) NOT NULL, 
	shift NVARCHAR(30) NOT NULL, 
	kind NVARCHAR(10) NOT NULL, 
	swipe_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id)
);

--GO--

IF OBJECT_ID(N'cashbox_receipts', N'U') IS NULL
CREATE TABLE cashbox_receipts (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NULL, 
	code NVARCHAR(20) NOT NULL, 
	name NVARCHAR(160) NOT NULL, 
	dept NVARCHAR(120) NOT NULL, 
	amount FLOAT NOT NULL, 
	reason NVARCHAR(200) NOT NULL, 
	note NVARCHAR(300) NOT NULL, 
	seq INTEGER NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id)
);

--GO--

IF OBJECT_ID(N'certificates', N'U') IS NULL
CREATE TABLE certificates (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	emp_code NVARCHAR(20) NOT NULL, 
	emp_name NVARCHAR(160) NOT NULL, 
	dept NVARCHAR(120) NOT NULL, 
	kind NVARCHAR(40) NOT NULL, 
	to_whom NVARCHAR(160) NOT NULL, 
	date DATETIME NOT NULL, 
	by_user NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'chat_messages', N'U') IS NULL
CREATE TABLE chat_messages (
	id INTEGER NOT NULL IDENTITY, 
	sender_id INTEGER NOT NULL, 
	recipient_id INTEGER NOT NULL, 
	body NVARCHAR(max) NOT NULL, 
	created_at DATETIME NOT NULL, 
	read_at DATETIME NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(sender_id) REFERENCES users (id), 
	FOREIGN KEY(recipient_id) REFERENCES users (id)
);

--GO--

IF OBJECT_ID(N'clinic_visits', N'U') IS NULL
CREATE TABLE clinic_visits (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	date DATETIME NOT NULL, 
	complaint NVARCHAR(200) NOT NULL, 
	diagnosis NVARCHAR(200) NOT NULL, 
	treatment NVARCHAR(200) NOT NULL, 
	rest_days INTEGER NOT NULL, 
	by_user NVARCHAR(60) NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id)
);

--GO--

IF OBJECT_ID(N'cost_moves', N'U') IS NULL
CREATE TABLE cost_moves (
	id INTEGER NOT NULL IDENTITY, 
	item_id INTEGER NOT NULL, 
	date DATETIME NOT NULL, 
	kind NVARCHAR(10) NOT NULL, 
	permit_no NVARCHAR(40) NOT NULL, 
	party NVARCHAR(160) NOT NULL, 
	qty FLOAT NOT NULL, 
	price FLOAT NOT NULL, 
	priced BIT NOT NULL, 
	bal_after FLOAT NOT NULL, 
	avg_after FLOAT NOT NULL, 
	notes NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(item_id) REFERENCES cost_items (id)
);

--GO--

IF OBJECT_ID(N'employee_balances', N'U') IS NULL
CREATE TABLE employee_balances (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	annual_total FLOAT NOT NULL, 
	casual_total FLOAT NOT NULL, 
	year INTEGER NOT NULL, 
	updated_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'employee_documents', N'U') IS NULL
CREATE TABLE employee_documents (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	doc_type NVARCHAR(80) NOT NULL, 
	file_path NVARCHAR(300) NOT NULL, 
	note NVARCHAR(200) NOT NULL, 
	uploaded_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'employee_effects', N'U') IS NULL
CREATE TABLE employee_effects (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	date DATETIME NOT NULL, 
	effect NVARCHAR(30) NOT NULL, 
	shift NVARCHAR(30) NOT NULL, 
	late_minutes INTEGER NOT NULL, 
	log_in NVARCHAR(10) NOT NULL, 
	out_time NVARCHAR(10) NOT NULL, 
	note NVARCHAR(200) NOT NULL, 
	extra NTEXT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'employee_exits', N'U') IS NULL
CREATE TABLE employee_exits (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	date DATETIME NOT NULL, 
	reason NVARCHAR(120) NOT NULL, 
	out_time NVARCHAR(10) NOT NULL, 
	back_time NVARCHAR(10) NOT NULL, 
	kind NVARCHAR(20) NOT NULL, 
	by_user NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id)
);

--GO--

IF OBJECT_ID(N'employee_income_values', N'U') IS NULL
CREATE TABLE employee_income_values (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	field_key NVARCHAR(60) NOT NULL, 
	value FLOAT NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'employee_salaries', N'U') IS NULL
CREATE TABLE employee_salaries (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	shamel FLOAT NOT NULL, 
	adaa FLOAT NOT NULL, 
	arbah FLOAT NOT NULL, 
	tamayoz FLOAT NOT NULL, 
	taqyeem FLOAT NOT NULL, 
	shahri FLOAT NOT NULL, 
	tamayoz1 FLOAT NOT NULL, 
	tamayoz2 FLOAT NOT NULL, 
	tamayoz3 FLOAT NOT NULL, 
	tamayoz20 FLOAT NOT NULL, 
	extra NVARCHAR(max) NOT NULL, 
	locked BIT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	updated_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'employee_shift_days', N'U') IS NULL
CREATE TABLE employee_shift_days (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	date DATETIME NOT NULL, 
	shift NVARCHAR(30) NOT NULL, 
	modified_by NVARCHAR(60) NOT NULL, 
	modified_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'invoices', N'U') IS NULL
CREATE TABLE invoices (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(40) NOT NULL, 
	date DATETIME NOT NULL, 
	customer_id INTEGER NOT NULL, 
	warehouse_id INTEGER NULL, 
	payment NVARCHAR(10) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	notes NVARCHAR(400) NOT NULL, 
	subtotal FLOAT NOT NULL, 
	discount FLOAT NOT NULL, 
	vat FLOAT NOT NULL, 
	total FLOAT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	kind NVARCHAR(10) NOT NULL, 
	ref_invoice_id INTEGER NULL, 
	eta_status NVARCHAR(20) NOT NULL, 
	eta_uuid NVARCHAR(40) NOT NULL, 
	eta_submission NVARCHAR(40) NOT NULL, 
	eta_error NVARCHAR(max) NOT NULL, 
	eta_env NVARCHAR(10) NOT NULL, 
	eta_sent_at DATETIME NULL, 
	delivery_id INTEGER NULL, 
	channel NVARCHAR(10) NOT NULL, 
	currency NVARCHAR(3) NOT NULL, 
	rate FLOAT NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(customer_id) REFERENCES customers (id), 
	FOREIGN KEY(warehouse_id) REFERENCES warehouses (id), 
	FOREIGN KEY(ref_invoice_id) REFERENCES invoices (id)
);

--GO--

IF OBJECT_ID(N'it_custody', N'U') IS NULL
CREATE TABLE it_custody (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	item NVARCHAR(120) NOT NULL, 
	serial NVARCHAR(80) NOT NULL, 
	qty INTEGER NOT NULL, 
	given_at DATETIME NOT NULL, 
	returned_at DATETIME NULL, 
	note NVARCHAR(200) NOT NULL, 
	status NVARCHAR(14) NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id)
);

--GO--

IF OBJECT_ID(N'journal_lines', N'U') IS NULL
CREATE TABLE journal_lines (
	id INTEGER NOT NULL IDENTITY, 
	entry_id INTEGER NOT NULL, 
	account NVARCHAR(160) NOT NULL, 
	sub NVARCHAR(160) NOT NULL, 
	debit FLOAT NOT NULL, 
	credit FLOAT NOT NULL, 
	notes NVARCHAR(200) NOT NULL, 
	sort INTEGER NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(entry_id) REFERENCES journal_entries (id)
);

--GO--

IF OBJECT_ID(N'leave_reconciles', N'U') IS NULL
CREATE TABLE leave_reconciles (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	emp_code NVARCHAR(20) NOT NULL, 
	emp_name NVARCHAR(160) NOT NULL, 
	dept NVARCHAR(120) NOT NULL, 
	year INTEGER NOT NULL, 
	annual FLOAT NOT NULL, 
	casual FLOAT NOT NULL, 
	note NVARCHAR(200) NOT NULL, 
	by_user NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'payments', N'U') IS NULL
CREATE TABLE payments (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	customer_id INTEGER NOT NULL, 
	amount FLOAT NOT NULL, 
	currency NVARCHAR(3) NOT NULL, 
	method NVARCHAR(20) NOT NULL, 
	ref NVARCHAR(60) NOT NULL, 
	bank NVARCHAR(80) NOT NULL, 
	account NVARCHAR(160) NOT NULL, 
	due_date DATETIME NULL, 
	notes NVARCHAR(300) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	cancel_reason NVARCHAR(200) NOT NULL, 
	check_state NVARCHAR(14) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(customer_id) REFERENCES customers (id)
);

--GO--

IF OBJECT_ID(N'payroll_entries', N'U') IS NULL
CREATE TABLE payroll_entries (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	year INTEGER NOT NULL, 
	month INTEGER NOT NULL, 
	taminat FLOAT NOT NULL, 
	shamel FLOAT NOT NULL, 
	adaa FLOAT NOT NULL, 
	arbah FLOAT NOT NULL, 
	company_ins FLOAT NOT NULL, 
	tax FLOAT NOT NULL, 
	zamala FLOAT NOT NULL, 
	prev_period FLOAT NOT NULL, 
	talafyat FLOAT NOT NULL, 
	other FLOAT NOT NULL, 
	salafyat FLOAT NOT NULL, 
	note NVARCHAR(250) NOT NULL, 
	days_absence FLOAT NOT NULL, 
	days_sick FLOAT NOT NULL, 
	days_injury FLOAT NOT NULL, 
	no_pay FLOAT NOT NULL, 
	delays FLOAT NOT NULL, 
	clinic FLOAT NOT NULL, 
	admin_penalty FLOAT NOT NULL, 
	pay_method NVARCHAR(10) NOT NULL, 
	left_work BIT NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'penalty_entries', N'U') IS NULL
CREATE TABLE penalty_entries (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	kind NVARCHAR(20) NOT NULL, 
	date DATETIME NOT NULL, 
	value FLOAT NOT NULL, 
	reason NVARCHAR(200) NOT NULL, 
	location NVARCHAR(120) NOT NULL, 
	note NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'permits', N'U') IS NULL
CREATE TABLE permits (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	customer_id INTEGER NOT NULL, 
	channel NVARCHAR(10) NOT NULL, 
	payment NVARCHAR(10) NOT NULL, 
	sale_type NVARCHAR(30) NOT NULL, 
	extra NTEXT NOT NULL, 
	currency NVARCHAR(3) NOT NULL, 
	rate FLOAT NOT NULL, 
	status NVARCHAR(20) NOT NULL, 
	notes NVARCHAR(400) NOT NULL, 
	subtotal FLOAT NOT NULL, 
	discount FLOAT NOT NULL, 
	vat FLOAT NOT NULL, 
	total FLOAT NOT NULL, 
	boxes FLOAT NOT NULL, 
	meters FLOAT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	submitted_at DATETIME NULL, 
	approved_by NVARCHAR(60) NOT NULL, 
	approved_at DATETIME NULL, 
	reject_reason NVARCHAR(300) NOT NULL, 
	wh_released BIT NOT NULL, 
	released_by NVARCHAR(60) NOT NULL, 
	released_at DATETIME NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(customer_id) REFERENCES customers (id)
);

--GO--

IF OBJECT_ID(N'qty_requests', N'U') IS NULL
CREATE TABLE qty_requests (
	id INTEGER NOT NULL IDENTITY, 
	at DATETIME NOT NULL, 
	delivery_id INTEGER NOT NULL, 
	delivery_line_id INTEGER NOT NULL, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	old_boxes FLOAT NOT NULL, 
	new_boxes FLOAT NOT NULL, 
	reason NVARCHAR(300) NOT NULL, 
	[user] NVARCHAR(60) NOT NULL, 
	status NVARCHAR(30) NOT NULL, 
	decided_by NVARCHAR(60) NOT NULL, 
	decided_at DATETIME NULL, 
	place NVARCHAR(60) NOT NULL, 
	mgr NVARCHAR(5) NOT NULL, 
	mgr_by NVARCHAR(60) NOT NULL, 
	mgr_at DATETIME NULL, 
	note NVARCHAR(300) NOT NULL, 
	seen INTEGER NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'transfer_requests', N'U') IS NULL
CREATE TABLE transfer_requests (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	at DATETIME NOT NULL, 
	from_id INTEGER NOT NULL, 
	to_id INTEGER NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	[user] NVARCHAR(60) NOT NULL, 
	status NVARCHAR(30) NOT NULL, 
	loc NVARCHAR(5) NOT NULL, 
	loc_by NVARCHAR(60) NOT NULL, 
	loc_at DATETIME NULL, 
	exp NVARCHAR(5) NOT NULL, 
	exp_by NVARCHAR(60) NOT NULL, 
	exp_at DATETIME NULL, 
	reason NVARCHAR(300) NOT NULL, 
	done_at DATETIME NULL, 
	seen INTEGER NOT NULL, 
	PRIMARY KEY (id), 
	UNIQUE (number)
);

--GO--

IF OBJECT_ID(N'transfer_lines', N'U') IS NULL
CREATE TABLE transfer_lines (
	id INTEGER NOT NULL IDENTITY, 
	request_id INTEGER NOT NULL, 
	item_id INTEGER NOT NULL, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	boxes FLOAT NOT NULL, 
	qty FLOAT NOT NULL, 
	from_before FLOAT NOT NULL, 
	to_before FLOAT NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'item_changes', N'U') IS NULL
CREATE TABLE item_changes (
	id INTEGER NOT NULL IDENTITY, 
	at DATETIME NOT NULL, 
	item_id INTEGER NOT NULL, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	side NVARCHAR(10) NOT NULL, 
	action NVARCHAR(20) NOT NULL, 
	field NVARCHAR(40) NOT NULL, 
	old_value NVARCHAR(200) NOT NULL, 
	new_value NVARCHAR(200) NOT NULL, 
	[user] NVARCHAR(60) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--
IF OBJECT_ID(N'customer_changes', N'U') IS NULL
CREATE TABLE customer_changes (
	id INTEGER NOT NULL IDENTITY, 
	at DATETIME NOT NULL, 
	customer_id INTEGER NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	action NVARCHAR(20) NOT NULL, 
	field NVARCHAR(40) NOT NULL, 
	old_value NVARCHAR(300) NOT NULL, 
	new_value NVARCHAR(300) NOT NULL, 
	[user] NVARCHAR(60) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--
IF OBJECT_ID(N'purchase_requests', N'U') IS NULL
CREATE TABLE purchase_requests (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATE NOT NULL, 
	dept NVARCHAR(100) NOT NULL, 
	requester NVARCHAR(100) NOT NULL, 
	wh NVARCHAR(80) NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	status NVARCHAR(20) NOT NULL, 
	done_ref NVARCHAR(60) NOT NULL, 
	reason NVARCHAR(200) NOT NULL, 
	[user] NVARCHAR(60) NOT NULL, 
	at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	UNIQUE (number)
);

--GO--
IF OBJECT_ID(N'purchase_request_lines', N'U') IS NULL
CREATE TABLE purchase_request_lines (
	id INTEGER NOT NULL IDENTITY, 
	request_id INTEGER NOT NULL, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	unit NVARCHAR(30) NOT NULL, 
	stock FLOAT NOT NULL, 
	qty FLOAT NOT NULL, 
	notes NVARCHAR(200) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--
IF OBJECT_ID(N'paytax_lines', N'U') IS NULL
CREATE TABLE paytax_lines (
	id INTEGER NOT NULL IDENTITY, 
	year INTEGER NOT NULL, 
	month INTEGER NOT NULL, 
	code NVARCHAR(30) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	national_id NVARCHAR(20) NOT NULL, 
	mobile NVARCHAR(20) NOT NULL, 
	ins_job NVARCHAR(150) NOT NULL, 
	company NVARCHAR(150) NOT NULL, 
	ins_no NVARCHAR(20) NOT NULL, 
	ins_date NVARCHAR(10) NOT NULL, 
	base FLOAT NOT NULL, 
	allowances FLOAT NOT NULL, 
	increments FLOAT NOT NULL, 
	emp_share FLOAT NOT NULL, 
	exemption FLOAT NOT NULL, 
	manual BIT NOT NULL, 
	by_user NVARCHAR(60) NOT NULL, 
	at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	UNIQUE (year, month, code)
);

--GO--
IF OBJECT_ID(N'daily_balances', N'U') IS NULL
CREATE TABLE daily_balances (
	id INTEGER NOT NULL IDENTITY, 
	date DATE NOT NULL, 
	warehouse_id INTEGER NOT NULL, 
	item_id INTEGER NOT NULL, 
	boxes FLOAT NOT NULL, 
	qty FLOAT NOT NULL, 
	by_user NVARCHAR(60) NOT NULL, 
	at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	UNIQUE (date, warehouse_id, item_id)
);

--GO--
IF OBJECT_ID(N'price_log', N'U') IS NULL
CREATE TABLE price_log (
	id INTEGER NOT NULL IDENTITY, 
	at DATETIME NOT NULL, 
	batch NVARCHAR(40) NOT NULL, 
	item_id INTEGER NOT NULL, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(200) NOT NULL, 
	old_price FLOAT NOT NULL, 
	new_price FLOAT NOT NULL, 
	method NVARCHAR(80) NOT NULL, 
	[user] NVARCHAR(60) NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(item_id) REFERENCES items (id)
);

--GO--

IF OBJECT_ID(N'purchases', N'U') IS NULL
CREATE TABLE purchases (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	supplier_id INTEGER NOT NULL, 
	warehouse_id INTEGER NULL, 
	ref NVARCHAR(60) NOT NULL, 
	total FLOAT NOT NULL, 
	kind NVARCHAR(20) NOT NULL, 
	deal_type NVARCHAR(40) NOT NULL, 
	supplier_tax NVARCHAR(30) NOT NULL, 
	before_tax FLOAT NOT NULL, 
	vat_rate FLOAT NOT NULL, 
	vat FLOAT NOT NULL, 
	wht_rate FLOAT NOT NULL, 
	wht FLOAT NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	cancel_reason NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(supplier_id) REFERENCES suppliers (id), 
	FOREIGN KEY(warehouse_id) REFERENCES warehouses (id)
);

--GO--

IF OBJECT_ID(N'salary_edit_logs', N'U') IS NULL
CREATE TABLE salary_edit_logs (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	emp_code NVARCHAR(20) NOT NULL, 
	emp_name NVARCHAR(160) NOT NULL, 
	field NVARCHAR(30) NOT NULL, 
	old_value FLOAT NOT NULL, 
	new_value FLOAT NOT NULL, 
	by_user NVARCHAR(60) NOT NULL, 
	seen BIT NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id)
);

--GO--

IF OBJECT_ID(N'salary_edit_permits', N'U') IS NULL
CREATE TABLE salary_edit_permits (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	emp_code NVARCHAR(20) NOT NULL, 
	requested_by NVARCHAR(60) NOT NULL, 
	reason NVARCHAR(200) NOT NULL, 
	status NVARCHAR(14) NOT NULL, 
	approved_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	approved_at DATETIME NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id)
);

--GO--

IF OBJECT_ID(N'spare_part_moves', N'U') IS NULL
CREATE TABLE spare_part_moves (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	part_id INTEGER NOT NULL, 
	direction NVARCHAR(10) NOT NULL, 
	qty FLOAT NOT NULL, 
	cost FLOAT NOT NULL, 
	supplier NVARCHAR(160) NOT NULL, 
	recipient NVARCHAR(160) NOT NULL, 
	ref NVARCHAR(60) NOT NULL, 
	reason NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(part_id) REFERENCES spare_parts (id)
);

--GO--

IF OBJECT_ID(N'supplier_payments', N'U') IS NULL
CREATE TABLE supplier_payments (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	date DATETIME NOT NULL, 
	supplier_id INTEGER NOT NULL, 
	amount FLOAT NOT NULL, 
	method NVARCHAR(20) NOT NULL, 
	ref NVARCHAR(60) NOT NULL, 
	notes NVARCHAR(300) NOT NULL, 
	status NVARCHAR(10) NOT NULL, 
	cancel_reason NVARCHAR(200) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(supplier_id) REFERENCES suppliers (id)
);

--GO--

IF OBJECT_ID(N'tamayoz_entries', N'U') IS NULL
CREATE TABLE tamayoz_entries (
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	year INTEGER NOT NULL, 
	month INTEGER NOT NULL, 
	shamel FLOAT NOT NULL, 
	tamayoz_fixed FLOAT NOT NULL, 
	tamayoz_prev FLOAT NOT NULL, 
	tax FLOAT NOT NULL, 
	penalty_days FLOAT NOT NULL, 
	pay_method NVARCHAR(20) NOT NULL, 
	left_work BIT NOT NULL, 
	note NVARCHAR(200) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'warnings', N'U') IS NULL
CREATE TABLE warnings (
	extra NTEXT NOT NULL, 
	id INTEGER NOT NULL IDENTITY, 
	employee_id INTEGER NOT NULL, 
	emp_code NVARCHAR(20) NOT NULL, 
	emp_name NVARCHAR(160) NOT NULL, 
	dept NVARCHAR(120) NOT NULL, 
	factory NVARCHAR(80) NOT NULL, 
	kind NVARCHAR(30) NOT NULL, 
	reason NVARCHAR(400) NOT NULL, 
	date DATETIME NOT NULL, 
	penalty NVARCHAR(100) NOT NULL, 
	by_user NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(employee_id) REFERENCES employees (id) ON DELETE CASCADE
);

--GO--

IF OBJECT_ID(N'deliveries', N'U') IS NULL
CREATE TABLE deliveries (
	id INTEGER NOT NULL IDENTITY, 
	number NVARCHAR(30) NOT NULL, 
	cp_number NVARCHAR(30) NOT NULL, 
	permit_id INTEGER NOT NULL, 
	customer_id INTEGER NOT NULL, 
	warehouse_id INTEGER NULL, 
	date DATETIME NOT NULL, 
	car NVARCHAR(60) NOT NULL, 
	driver NVARCHAR(100) NOT NULL, 
	driver_phone NVARCHAR(40) NOT NULL, 
	trailer NVARCHAR(60) NOT NULL, 
	rep NVARCHAR(100) NOT NULL, 
	country NVARCHAR(60) NOT NULL, 
	container NVARCHAR(120) NOT NULL, 
	port_loading NVARCHAR(120) NOT NULL, 
	port_discharge NVARCHAR(120) NOT NULL, 
	net_weight NVARCHAR(40) NOT NULL, 
	gross_weight NVARCHAR(40) NOT NULL, 
	stands NVARCHAR(40) NOT NULL, 
	pallets NVARCHAR(40) NOT NULL, 
	notes NVARCHAR(400) NOT NULL, 
	status NVARCHAR(20) NOT NULL, 
	subtotal FLOAT NOT NULL, 
	discount FLOAT NOT NULL, 
	vat FLOAT NOT NULL, 
	total FLOAT NOT NULL, 
	boxes FLOAT NOT NULL, 
	meters FLOAT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	exit_by NVARCHAR(60) NOT NULL, 
	exit_at DATETIME NULL, 
	reviewed_by NVARCHAR(60) NOT NULL, 
	reviewed_at DATETIME NULL, 
	review_notes NVARCHAR(300) NOT NULL, 
	invoice_id INTEGER NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(permit_id) REFERENCES permits (id), 
	FOREIGN KEY(customer_id) REFERENCES customers (id), 
	FOREIGN KEY(warehouse_id) REFERENCES warehouses (id), 
	FOREIGN KEY(invoice_id) REFERENCES invoices (id)
);

--GO--

IF OBJECT_ID(N'invoice_lines', N'U') IS NULL
CREATE TABLE invoice_lines (
	id INTEGER NOT NULL IDENTITY, 
	invoice_id INTEGER NOT NULL, 
	line_no INTEGER NOT NULL, 
	item_id INTEGER NULL, 
	code NVARCHAR(40) NOT NULL, 
	gs1 NVARCHAR(20) NOT NULL, 
	description NVARCHAR(300) NOT NULL, 
	size NVARCHAR(30) NOT NULL, 
	sorting NVARCHAR(20) NOT NULL, 
	color NVARCHAR(60) NOT NULL, 
	tone NVARCHAR(30) NOT NULL, 
	boxes FLOAT NOT NULL, 
	qty FLOAT NOT NULL, 
	unit_price FLOAT NOT NULL, 
	discount_pct FLOAT NOT NULL, 
	net FLOAT NOT NULL, 
	vat_rate FLOAT NOT NULL, 
	vat FLOAT NOT NULL, 
	total FLOAT NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(invoice_id) REFERENCES invoices (id), 
	FOREIGN KEY(item_id) REFERENCES items (id)
);

--GO--

IF OBJECT_ID(N'permit_lines', N'U') IS NULL
CREATE TABLE permit_lines (
	id INTEGER NOT NULL IDENTITY, 
	permit_id INTEGER NOT NULL, 
	line_no INTEGER NOT NULL, 
	item_id INTEGER NULL, 
	code NVARCHAR(40) NOT NULL, 
	description NVARCHAR(300) NOT NULL, 
	size NVARCHAR(30) NOT NULL, 
	sorting NVARCHAR(20) NOT NULL, 
	color NVARCHAR(60) NOT NULL, 
	tone NVARCHAR(30) NOT NULL, 
	m_per_box FLOAT NOT NULL, 
	boxes FLOAT NOT NULL, 
	qty FLOAT NOT NULL, 
	unit_price FLOAT NOT NULL, 
	discount_pct FLOAT NOT NULL, 
	net FLOAT NOT NULL, 
	vat_rate FLOAT NOT NULL, 
	vat FLOAT NOT NULL, 
	total FLOAT NOT NULL, 
	delivered_boxes FLOAT NOT NULL, 
	delivered_qty FLOAT NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(permit_id) REFERENCES permits (id), 
	FOREIGN KEY(item_id) REFERENCES items (id)
);

--GO--

IF OBJECT_ID(N'purchase_lines', N'U') IS NULL
CREATE TABLE purchase_lines (
	id INTEGER NOT NULL IDENTITY, 
	purchase_id INTEGER NOT NULL, 
	item_id INTEGER NOT NULL, 
	code NVARCHAR(40) NOT NULL, 
	description NVARCHAR(200) NOT NULL, 
	boxes FLOAT NOT NULL, 
	qty FLOAT NOT NULL, 
	unit_cost FLOAT NOT NULL, 
	total FLOAT NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(purchase_id) REFERENCES purchases (id) ON DELETE CASCADE, 
	FOREIGN KEY(item_id) REFERENCES items (id)
);

--GO--

IF OBJECT_ID(N'stock_moves', N'U') IS NULL
CREATE TABLE stock_moves (
	id INTEGER NOT NULL IDENTITY, 
	date DATETIME NOT NULL, 
	item_id INTEGER NOT NULL, 
	warehouse_id INTEGER NOT NULL, 
	qty FLOAT NOT NULL, 
	boxes FLOAT NOT NULL, 
	kind NVARCHAR(20) NOT NULL, 
	invoice_id INTEGER NULL, 
	notes NVARCHAR(300) NOT NULL, 
	supplier NVARCHAR(160) NOT NULL, 
	ref_no NVARCHAR(60) NOT NULL, 
	unit_cost FLOAT NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(item_id) REFERENCES items (id), 
	FOREIGN KEY(warehouse_id) REFERENCES warehouses (id), 
	FOREIGN KEY(invoice_id) REFERENCES invoices (id)
);

--GO--

IF OBJECT_ID(N'delivery_lines', N'U') IS NULL
CREATE TABLE delivery_lines (
	id INTEGER NOT NULL IDENTITY, 
	delivery_id INTEGER NOT NULL, 
	permit_line_id INTEGER NULL, 
	line_no INTEGER NOT NULL, 
	item_id INTEGER NULL, 
	code NVARCHAR(40) NOT NULL, 
	description NVARCHAR(300) NOT NULL, 
	size NVARCHAR(30) NOT NULL, 
	sorting NVARCHAR(20) NOT NULL, 
	color NVARCHAR(60) NOT NULL, 
	tone NVARCHAR(30) NOT NULL, 
	m_per_box FLOAT NOT NULL, 
	boxes FLOAT NOT NULL, 
	qty FLOAT NOT NULL, 
	unit_price FLOAT NOT NULL, 
	discount_pct FLOAT NOT NULL, 
	net FLOAT NOT NULL, 
	vat_rate FLOAT NOT NULL, 
	vat FLOAT NOT NULL, 
	total FLOAT NOT NULL, 
	PRIMARY KEY (id), 
	FOREIGN KEY(delivery_id) REFERENCES deliveries (id), 
	FOREIGN KEY(permit_line_id) REFERENCES permit_lines (id), 
	FOREIGN KEY(item_id) REFERENCES items (id)
);

--GO--

IF OBJECT_ID(N'trash', N'U') IS NULL
CREATE TABLE trash (
	id INTEGER NOT NULL IDENTITY, 
	at DATETIME NOT NULL, 
	username NVARCHAR(60) NOT NULL, 
	mode NVARCHAR(10) NOT NULL, 
	section NVARCHAR(80) NOT NULL, 
	kind NVARCHAR(60) NOT NULL, 
	title NVARCHAR(300) NOT NULL, 
	reason NVARCHAR(300) NOT NULL, 
	table_name NVARCHAR(60) NOT NULL, 
	row_id INTEGER NOT NULL, 
	payload NTEXT NOT NULL, 
	old BIT NOT NULL, 
	restored_at DATETIME NULL, 
	restored_by NVARCHAR(60) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'pay_runs', N'U') IS NULL
CREATE TABLE pay_runs (
	id INTEGER NOT NULL IDENTITY, 
	kind NVARCHAR(10) NOT NULL, 
	year INTEGER NOT NULL, 
	month INTEGER NOT NULL, 
	title NVARCHAR(150) NOT NULL, 
	params NVARCHAR(MAX) NOT NULL, 
	created_by NVARCHAR(60) NOT NULL, 
	created_at DATETIME NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF OBJECT_ID(N'leave_years', N'U') IS NULL
CREATE TABLE leave_years (
    id INT IDENTITY(1,1) PRIMARY KEY,
    employee_id INT NULL,
    year INT NULL DEFAULT 0,
    annual FLOAT NULL DEFAULT 0,
    casual FLOAT NULL DEFAULT 0,
    carry BIT NULL DEFAULT 0,
    used_a FLOAT NULL DEFAULT 0,
    used_c FLOAT NULL DEFAULT 0,
    updated_at DATETIME NULL
);

--GO--

IF OBJECT_ID(N'pay_run_lines', N'U') IS NULL
CREATE TABLE pay_run_lines (
	id INTEGER NOT NULL IDENTITY, 
	run_id INTEGER NOT NULL, 
	employee_id INTEGER NOT NULL, 
	code NVARCHAR(40) NOT NULL, 
	name NVARCHAR(150) NOT NULL, 
	dept NVARCHAR(150) NOT NULL, 
	cat NVARCHAR(40) NOT NULL, 
	base FLOAT NOT NULL, 
	days NVARCHAR(MAX) NOT NULL, 
	h1 FLOAT NOT NULL, 
	h2 FLOAT NOT NULL, 
	h3 FLOAT NOT NULL, 
	d_abs FLOAT NOT NULL, 
	d_ann FLOAT NOT NULL, 
	d_nopay FLOAT NOT NULL, 
	d_sick FLOAT NOT NULL, 
	d_inj FLOAT NOT NULL, 
	d_clin FLOAT NOT NULL, 
	amount FLOAT NOT NULL, 
	tax_mode NVARCHAR(10) NOT NULL, 
	tax_val FLOAT NOT NULL, 
	tax_f NVARCHAR(200) NOT NULL, 
	pay_method NVARCHAR(20) NOT NULL, 
	removed BIT NOT NULL, 
	note NVARCHAR(200) NOT NULL, 
	PRIMARY KEY (id)
);

--GO--

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name=N'ix_leave_years_emp') CREATE INDEX ix_leave_years_emp ON leave_years(employee_id);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name=N'ix_pay_run_lines_run') CREATE INDEX ix_pay_run_lines_run ON pay_run_lines(run_id);
