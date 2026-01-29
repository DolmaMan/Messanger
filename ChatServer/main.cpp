#define SQLITECPP_COMPILE_DLL
//#define CROW_MAIN
#define _CRT_SECURE_NO_WARNINGS

#include <crow.h>
#include <SQLiteCpp/SQLiteCpp.h>
#include <chrono>
#include <iomanip>
#include <sstream>
#include <vector>
#include<map>

std::string getCurrentTimestamp() {
    auto now = std::chrono::system_clock::now();
    auto time = std::chrono::system_clock::to_time_t(now);
    std::stringstream ss;
    ss << std::put_time(std::localtime(&time), "%Y-%m-%d %H:%M:%S");
    return ss.str();
}

void initDatabase(SQLite::Database& db) {
    db.exec("DROP TABLE IF EXISTS message");
    db.exec("DROP TABLE IF EXISTS userChat");
    db.exec("DROP TABLE IF EXISTS contact");
    db.exec("DROP TABLE IF EXISTS chat");
    db.exec("DROP TABLE IF EXISTS user");

    db.exec("CREATE TABLE user ("
        "id INTEGER PRIMARY KEY AUTOINCREMENT, "
        "name TEXT NOT NULL, "
        "login TEXT NOT NULL UNIQUE, "
        "password TEXT NOT NULL, "
        "createdAt TEXT NOT NULL)");

    db.exec("CREATE TABLE chat ("
        "id INTEGER PRIMARY KEY AUTOINCREMENT, "
        "name TEXT NULL, "
        "isGroup INTEGER DEFAULT 0, "
        "createdAt TEXT NOT NULL)");

    db.exec("CREATE TABLE userChat ("
        "userId INTEGER NOT NULL, "
        "chatId INTEGER NOT NULL, "
        "joinedAt TEXT NOT NULL, "
        "PRIMARY KEY(userId, chatId), "
        "FOREIGN KEY(userId) REFERENCES user(id) ON DELETE CASCADE, "
        "FOREIGN KEY(chatId) REFERENCES chat(id) ON DELETE CASCADE)");

    db.exec("CREATE TABLE contact ("
        "id INTEGER PRIMARY KEY AUTOINCREMENT, "
        "userId1 INTEGER NOT NULL, "
        "userId2 INTEGER NOT NULL, "
        "createdAt TEXT NOT NULL, "
        "FOREIGN KEY (userId1) REFERENCES user(id) ON DELETE CASCADE, "
        "FOREIGN KEY (userId2) REFERENCES user(id) ON DELETE CASCADE, "
        "UNIQUE(userId1, userId2))");

    db.exec("CREATE TABLE message ("
        "id INTEGER PRIMARY KEY AUTOINCREMENT, "
        "userId INTEGER NOT NULL, "
        "chatId INTEGER NOT NULL, "
        "msg TEXT NOT NULL, "
        "sendDate TEXT NOT NULL, "
        "replyId INTEGER, "
        "resendId INTEGER, "
        "editedAt TEXT, "
        "FOREIGN KEY (userId) REFERENCES user(id) ON DELETE CASCADE, "
        "FOREIGN KEY (chatId) REFERENCES chat(id) ON DELETE CASCADE, "
        "FOREIGN KEY (replyId) REFERENCES message(id), "
        "FOREIGN KEY (resendId) REFERENCES message(id))");
}

int main() {
    crow::SimpleApp app;
    SQLite::Database db("messenger.db", SQLite::OPEN_CREATE | SQLite::OPEN_READWRITE);

    //initDatabase(db);

    // USER ROUTES

    // Register user
    CROW_ROUTE(app, "/api/users/register").methods("POST"_method)
        ([&db](const crow::request& req) {
        auto body = crow::json::load(req.body);
        if (!body || !body.has("name") || !body.has("login") || !body.has("password"))
            return crow::response(400, "Missing required fields");

        try {
            SQLite::Statement query(db, "INSERT INTO user (name, login, password, createdAt) VALUES (?, ?, ?, ?)");
            query.bind(1, body["name"].s());
            query.bind(2, body["login"].s());
            query.bind(3, body["password"].s());
            query.bind(4, getCurrentTimestamp());
            int a = query.exec();
            
            int userId = static_cast<int>(db.getLastInsertRowid());
            crow::json::wvalue response;
            response["id"] = userId;
            response["message"] = "User registered successfully";
            return crow::response(201, response);
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    //Login user
    CROW_ROUTE(app, "/api/users/login").methods("POST"_method)
        ([&db](const crow::request& req) {
        auto body = crow::json::load(req.body);
        if (!body || !body.has("login") || !body.has("password"))
            return crow::response(400, "Missing login or password");

        try {
            SQLite::Statement query(db, "SELECT id, name FROM user WHERE login = ? AND password = ?");
            query.bind(1, body["login"].s());
            query.bind(2, body["password"].s());

            if (query.executeStep()) {
                crow::json::wvalue response;
                response["id"] = query.getColumn(0).getInt();
                response["name"] = query.getColumn(1).getText();
                response["message"] = "Login successful";
                return crow::response(200, response);
            }
            return crow::response(401, "Invalid credentials");
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    //// Get user by ID
    CROW_ROUTE(app, "/api/users/<int>")
        ([&db](int userId) {
        try {
            SQLite::Statement query(db, "SELECT id, name, login, createdAt FROM user WHERE id = ?");
            query.bind(1, userId);

            if (query.executeStep()) {
                crow::json::wvalue user;
                user["id"] = query.getColumn(0).getInt();
                user["name"] = query.getColumn(1).getText();
                user["login"] = query.getColumn(2).getText();
                user["createdAt"] = query.getColumn(3).getText();
                return crow::response(200, user);
            }
            return crow::response(404, "User not found");
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // Search users by login (for adding contacts)
    CROW_ROUTE(app, "/api/users/search/<string>")
        ([&db](std::string searchTerm) {
        try {
            SQLite::Statement query(db, "SELECT id, name, login FROM user WHERE login LIKE ? LIMIT 20");
            query.bind(1, "%" + searchTerm + "%");

            std::vector<crow::json::wvalue> users;
            while (query.executeStep()) {
                crow::json::wvalue user;
                user["id"] = query.getColumn(0).getInt();
                user["name"] = query.getColumn(1).getText();
                user["login"] = query.getColumn(2).getText();
                users.push_back(std::move(user));
            }

            crow::json::wvalue response;
            response["users"] = std::move(users);
            return crow::response(200, response);
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // CONTACT ROUTES

    // Add contact
    CROW_ROUTE(app, "/api/contacts").methods("POST"_method)
        ([&db](const crow::request& req) {
        auto body = crow::json::load(req.body);
        if (!body || !body.has("userId1") || !body.has("userId2"))
            return crow::response(400, "Missing required fields");

        try {
            int user1 = body["userId1"].i();
            int user2 = body["userId2"].i();

            if (user1 == user2)
                return crow::response(400, "Cannot add yourself as contact");

            // Ensure consistent ordering
            //if (user1 > user2) std::swap(user1, user2);

            SQLite::Statement query(db, "INSERT INTO contact (userId1, userId2, createdAt) VALUES (?, ?, ?)");
            query.bind(1, user1);
            query.bind(2, user2);
            query.bind(3, getCurrentTimestamp());
            query.exec();

            return crow::response(201, "Contact added");
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // Get user contacts
    CROW_ROUTE(app, "/api/contacts/<int>")
        ([&db](int userId) {
        try {
            SQLite::Statement query(db,
                "SELECT u.id, u.name, u.login FROM user u "
                "INNER JOIN contact c ON (c.userId2 = u.id AND c.userId1 = ?)");
            //"OR (c.userId1 = u.id AND c.userId2 = ?)"
            query.bind(1, userId);

            std::vector<crow::json::wvalue> contacts;
            while (query.executeStep()) {
                crow::json::wvalue contact;
                contact["id"] = query.getColumn(0).getInt();
                contact["name"] = query.getColumn(1).getText();
                contact["login"] = query.getColumn(2).getText();
                contacts.push_back(std::move(contact));
            }

            crow::json::wvalue response;
            response["contacts"] = std::move(contacts);
            return crow::response(200, response);
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // Delete contact
    CROW_ROUTE(app, "/api/contacts/<int>/<int>").methods("DELETE"_method)
        ([&db](int userId1, int userId2) {
        try {
            //if (userId1 > userId2) std::swap(userId1, userId2);

            SQLite::Statement query(db, "DELETE FROM contact WHERE userId1 = ? AND userId2 = ?");
            query.bind(1, userId1);
            query.bind(2, userId2);
            query.exec();

            return crow::response(200, "Contact deleted");
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // CHAT ROUTES

    // Create chat
    CROW_ROUTE(app, "/api/chats").methods(crow::HTTPMethod::Post)
        ([&db](const crow::request& req) {
        auto body = crow::json::load(req.body);
        if (!body || !body.has("name") || !body.has("userIds"))
            return crow::response(400, "Missing required fields");

        try {
            bool isGroup = body["userIds"].size() > 2;

            if (!isGroup) {
                std::vector<int> userIds;
                for (const auto& userId : body["userIds"]) {
                    userIds.push_back(userId.i());
                }

                SQLite::Statement checkQuery(db,
                    "SELECT c.id FROM chat c "
                    "INNER JOIN userChat uc1 ON c.id = uc1.chatId "
                    "INNER JOIN userChat uc2 ON c.id = uc2.chatId "
                    "WHERE c.isGroup = 0 "
                    "AND uc1.userId = ? "
                    "AND uc2.userId = ? "
                    "AND (SELECT COUNT(*) FROM userChat WHERE chatId = c.id) = 2");

                checkQuery.bind(1, userIds[0]);
                checkQuery.bind(2, userIds[1]);

                if (checkQuery.executeStep()) {
                    crow::json::wvalue response;
                    response["error"] = "Private chat with this user already exists";
                    response["existingChatId"] = checkQuery.getColumn(0).getInt();
                    return crow::response(409, response);
                }
            }

            db.exec("BEGIN TRANSACTION");

            SQLite::Statement chatQuery(db, "INSERT INTO chat (name, isGroup, createdAt) VALUES (?, ?, ?)");
            chatQuery.bind(1, body["name"].s());
            chatQuery.bind(2, isGroup ? 1 : 0);
            chatQuery.bind(3, getCurrentTimestamp());
            chatQuery.exec();

            int chatId = static_cast<int>(db.getLastInsertRowid());

            SQLite::Statement userChatQuery(db, "INSERT INTO userChat (userId, chatId, joinedAt) VALUES (?, ?, ?)");
            for (const auto& userId : body["userIds"]) {
                userChatQuery.reset();
                userChatQuery.bind(1, userId.i());
                userChatQuery.bind(2, chatId);
                userChatQuery.bind(3, getCurrentTimestamp());
                userChatQuery.exec();
            }

            db.exec("COMMIT");

            crow::json::wvalue response;
            response["id"] = chatId;
            response["message"] = "Chat created";
            return crow::response(201, response);
        }
        catch (const std::exception& e) {
            db.exec("ROLLBACK");
            return crow::response(400, e.what());
        }
            });


    // Получение чатов пользователя
    CROW_ROUTE(app, "/api/chats/user/<int>")
        ([&db](int userId) {
        try {
            SQLite::Statement query(db,
                "SELECT c.id, c.name, c.isGroup, c.createdAt, "
                "m.msg as lastMessage, m.sendDate as lastMessageTime, u.name as lastMessageUser "
                "FROM chat c "
                "INNER JOIN userChat uc ON uc.chatId = c.id "
                "LEFT JOIN message m ON m.id = ( "
                "    SELECT id FROM message WHERE chatId = c.id ORDER BY sendDate DESC LIMIT 1 ) "
                "LEFT JOIN user u ON u.id = m.userId "
                "WHERE uc.userId = ? "
                "ORDER BY COALESCE(m.sendDate, c.createdAt) DESC");
            query.bind(1, userId);

            crow::json::wvalue::list chats;
            while (query.executeStep()) {
                crow::json::wvalue chat;
                int chatId = query.getColumn(0).getInt();
                bool isGroup = query.getColumn(2).getInt() == 1;

                chat["id"] = chatId;
                chat["isGroup"] = isGroup;
                chat["createdAt"] = query.getColumn(3).getText();

                if (isGroup) {
                    chat["name"] = query.getColumn(1).getText();
                }
                else {
                    SQLite::Statement otherUserQuery(db,
                        "SELECT u.name FROM user u "
                        "INNER JOIN userChat uc ON uc.userId = u.id "
                        "WHERE uc.chatId = ? AND u.id != ?");
                    otherUserQuery.bind(1, chatId);
                    otherUserQuery.bind(2, userId);

                    if (otherUserQuery.executeStep()) {
                        chat["name"] = otherUserQuery.getColumn(0).getText();
                    }
                    else {
                        chat["name"] = query.getColumn(1).getText();
                    }
                }

                // Последнее сообщение
                if (!query.getColumn(4).isNull()) {
                    chat["lastMessage"] = query.getColumn(4).getText();
                    chat["lastMessageTime"] = query.getColumn(5).getText();
                    chat["lastMessageUser"] = query.getColumn(6).getText();
                }

                chats.push_back(std::move(chat));
            }

            crow::json::wvalue response;
            response["chats"] = std::move(chats);
            return crow::response(200, response);
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });


    // MESSAGE ROUTES

    // Send message
    CROW_ROUTE(app, "/api/messages").methods("POST"_method)
        ([&db](const crow::request& req) {
        auto body = crow::json::load(req.body);
        if (!body || !body.has("userId") || !body.has("chatId") || !body.has("msg"))
            return crow::response(400, "Missing required fields");

        try {
            SQLite::Statement query(db,
                "INSERT INTO message (userId, chatId, msg, sendDate, replyId, resendId) "
                "VALUES (?, ?, ?, ?, ?, ?)");
            query.bind(1, body["userId"].i());
            query.bind(2, body["chatId"].i());
            query.bind(3, body["msg"].s());
            query.bind(4, getCurrentTimestamp());

            if (body["replyId"].i() != 0)
                query.bind(5, body["replyId"].i());
            else
                query.bind(5);

            if (body["resendId"].i() != 0)
                query.bind(6, body["resendId"].i());
            else
                query.bind(6);

            query.exec();

            int messageId = static_cast<int>(db.getLastInsertRowid());
            crow::json::wvalue response;
            response["id"] = messageId;
            response["message"] = "Message sent";
            return crow::response(201, response);
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // Get chat messages
    CROW_ROUTE(app, "/api/messages/chat/<int>")
        ([&db](int chatId) {
        try {
            SQLite::Statement query(db,
                "SELECT m.id, m.userId, u.name, m.msg, m.sendDate, m.replyId, m.resendId, m.editedAt "
                "FROM message m INNER JOIN user u ON m.userId = u.id "
                "WHERE m.chatId = ? ORDER BY m.sendDate ASC");
            query.bind(1, chatId);

            std::vector<crow::json::wvalue> messages;
            while (query.executeStep()) {
                crow::json::wvalue msg;
                msg["id"] = query.getColumn(0).getInt();
                msg["userId"] = query.getColumn(1).getInt();
                msg["userName"] = query.getColumn(2).getText();
                msg["msg"] = query.getColumn(3).getText();
                msg["sendDate"] = query.getColumn(4).getText();

                if (!query.getColumn(5).isNull())
                    msg["replyId"] = query.getColumn(5).getInt();
                if (!query.getColumn(6).isNull())
                    msg["resendId"] = query.getColumn(6).getInt();

                if (!query.getColumn(7).isNull())
                    msg["editedAt"] = query.getColumn(7).getText();

                messages.push_back(std::move(msg));
            }

            crow::json::wvalue response;
            response["messages"] = std::move(messages);
            return crow::response(200, response);
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // Edit message
    CROW_ROUTE(app, "/api/messages/<int>/edit").methods("PUT"_method)
        ([&db](const crow::request& req, int messageId) {
        auto body = crow::json::load(req.body);
        if (!body || !body.has("msg"))
            return crow::response(400, "Missing message text");

        try {
            SQLite::Statement query(db, "UPDATE message SET msg = ?, editedAt = ? WHERE id = ?");
            query.bind(1, body["msg"].s());
            query.bind(2, getCurrentTimestamp());
            query.bind(3, messageId);
            query.exec();
            return crow::response(200, "Message edited");
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // Delete message
    CROW_ROUTE(app, "/api/messages/<int>/delete").methods("DELETE"_method)
        ([&db](int messageId) {
        try {
            db.exec("BEGIN TRANSACTION");

            SQLite::Statement updateRepliesQuery(db,
                "UPDATE message SET replyId = NULL WHERE replyId = ?");
            updateRepliesQuery.bind(1, messageId);
            updateRepliesQuery.exec();

            SQLite::Statement deleteQuery(db,
                "DELETE FROM message WHERE id = ?");
            deleteQuery.bind(1, messageId);
            deleteQuery.exec();

            db.exec("COMMIT");
            return crow::response(200, "Message deleted");
        }
        catch (const std::exception& e) {
            db.exec("ROLLBACK");
            return crow::response(400, e.what());
        }
            });

    // Get message by ID (for reply/forward info)
    CROW_ROUTE(app, "/api/messages/<int>")
        ([&db](int messageId) {
        try {
            SQLite::Statement query(db,
                "SELECT m.id, m.userId, u.name, m.msg, m.sendDate "
                "FROM message m INNER JOIN user u ON m.userId = u.id "
                "WHERE m.id = ?");
            query.bind(1, messageId);

            if (query.executeStep()) {
                crow::json::wvalue msg;
                msg["id"] = query.getColumn(0).getInt();
                msg["userId"] = query.getColumn(1).getInt();
                msg["userName"] = query.getColumn(2).getText();
                msg["msg"] = query.getColumn(3).getText();
                msg["sendDate"] = query.getColumn(4).getText();
                return crow::response(200, msg);
            }
            return crow::response(404, "Message not found");
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    CROW_ROUTE(app, "/api/chats/<int>/leave/<int>").methods(crow::HTTPMethod::Delete)
        ([&db](int chatId, int userId) {
        try {
            SQLite::Statement query(db,
                "DELETE FROM userChat WHERE chatId = ? AND userId = ?");
            query.bind(1, chatId);
            query.bind(2, userId);
            query.exec();

            // Check if chat is now empty
            SQLite::Statement countQuery(db,
                "SELECT COUNT(*) FROM userChat WHERE chatId = ?");
            countQuery.bind(1, chatId);

            if (countQuery.executeStep() && countQuery.getColumn(0).getInt() == 0) {
                // Delete empty chat
                SQLite::Statement deleteChatQuery(db, "DELETE FROM chat WHERE id = ?");
                deleteChatQuery.bind(1, chatId);
                deleteChatQuery.exec();
            }

            return crow::response(200, "Left chat successfully");
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    // Get chat members
    CROW_ROUTE(app, "/api/chats/<int>/members")
        ([&db](int chatId) {
        try {
            SQLite::Statement query(db,
                "SELECT u.id, u.name, u.login, uc.joinedAt "
                "FROM user u "
                "INNER JOIN userChat uc ON uc.userId = u.id "
                "WHERE uc.chatId = ?");
            query.bind(1, chatId);

            std::vector<crow::json::wvalue> members;
            while (query.executeStep()) {
                crow::json::wvalue member;
                member["id"] = query.getColumn(0).getInt();
                member["name"] = query.getColumn(1).getText();
                member["login"] = query.getColumn(2).getText();
                member["joinedAt"] = query.getColumn(3).getText();
                members.push_back(std::move(member));
            }

            crow::json::wvalue response;
            response["members"] = std::move(members);
            return crow::response(200, response);
        }
        catch (const std::exception& e) {
            return crow::response(400, e.what());
        }
            });

    app.port(8080).multithreaded().run();
    return 0;
}