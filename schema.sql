CREATE TABLE IF NOT EXISTS users(id INTEGER PRIMARY KEY, login TEXT UNIQUE NOT NULL, hash TEXT NOT NULL, phone TEXT, address TEXT, role TEXT CHECK(role IN ('manager','customer')));
CREATE TABLE IF NOT EXISTS products(id INTEGER PRIMARY KEY,name TEXT,price INTEGER CHECK(price>0),description TEXT,purchases INTEGER DEFAULT 0,type TEXT,active INTEGER DEFAULT 1);
CREATE TABLE IF NOT EXISTS sizes(id INTEGER PRIMARY KEY,product INTEGER REFERENCES products,letter TEXT,number INTEGER,stock INTEGER CHECK(stock>=0),UNIQUE(product,letter));
CREATE TABLE IF NOT EXISTS orders(id INTEGER PRIMARY KEY,created TEXT DEFAULT CURRENT_TIMESTAMP,status TEXT DEFAULT 'new',buyer INTEGER REFERENCES users);
CREATE TABLE IF NOT EXISTS items(orderId INTEGER REFERENCES orders,sizeId INTEGER REFERENCES sizes,quantity INTEGER CHECK(quantity>0),price INTEGER,PRIMARY KEY(orderId,sizeId));
INSERT OR IGNORE INTO products VALUES(1,'Футболка Лето',1490,'Хлопок, белая',0,'Футболка',1),(2,'Свитшот Город',2490,'Графитовый',0,'Свитшот',1);
INSERT OR IGNORE INTO sizes VALUES(1,1,'S',44,12),(2,1,'M',46,15),(3,1,'L',48,10),(4,1,'XL',50,7),(5,2,'M',46,6);
