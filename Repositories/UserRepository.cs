
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using TaxBenefitTracker.Models;
using TaxBenefitTracker.Services;

namespace TaxBenefitTracker.Repositories;

public class UserRepository
{
    private readonly DatabaseService _databaseService;
    private readonly AuthenticationService _authenticationService;

    public UserRepository(DatabaseService databaseService)
    {
        _databaseService = databaseService;
        _authenticationService = new AuthenticationService();
    }

    // ==========================================
    // CREATE USER
    // ==========================================

    public long AddUser(
        string username,
        string firstName,
        string lastName,
        DateOnly dateOfBirth,
        string pin)
    {
        var user = new User
        {
            Username = username,
            FirstName = firstName,
            LastName = lastName,
            DateOfBirth = dateOfBirth
        };

        ValidateUser(user);

        var (hash, salt) =
            _authenticationService.HashPin(pin);

        using var connection =
            _databaseService.GetConnection();

        using var command = connection.CreateCommand();

        command.CommandText = @"
            INSERT INTO Users (
                username,
                first_name,
                last_name,
                date_of_birth,
                pin_hash,
                pin_salt
            )
            VALUES (
                $username,
                $firstName,
                $lastName,
                $dateOfBirth,
                $pinHash,
                $pinSalt
            )
            RETURNING user_id;
        ";

        AddUserParameters(command, user);

        command.Parameters.AddWithValue(
            "$pinHash", hash);

        command.Parameters.AddWithValue(
            "$pinSalt", salt);

        return Convert.ToInt64(command.ExecuteScalar());
    }

    // ==========================================
    // GET ALL USERS
    // ==========================================

    public List<User> GetAllUsers()
    {
        var users = new List<User>();

        using var connection =
            _databaseService.GetConnection();

        using var command = connection.CreateCommand();

        command.CommandText = @"
            SELECT
                user_id,
                username,
                first_name,
                last_name,
                date_of_birth,
                pin_hash,
                pin_salt,
                failed_attempts,
                locked_until
            FROM Users
            ORDER BY first_name, last_name, username;
        ";

        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            users.Add(ReadUser(reader));
        }

        return users;
    }

    // ==========================================
    // GET USER BY ID
    // ==========================================

    public User? GetUserById(long userId)
    {
        using var connection =
            _databaseService.GetConnection();

        using var command = connection.CreateCommand();

        command.CommandText = @"
            SELECT
                user_id,
                username,
                first_name,
                last_name,
                date_of_birth,
                pin_hash,
                pin_salt,
                failed_attempts,
                locked_until
            FROM Users
            WHERE user_id = $userId;
        ";

        command.Parameters.AddWithValue(
            "$userId", userId);

        using var reader = command.ExecuteReader();

        if (reader.Read())
        {
            return ReadUser(reader);
        }

        return null;
    }

    // ==========================================
    // GET USER BY USERNAME
    // ==========================================

    public User? GetUserByUsername(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return null;
        }

        using var connection =
            _databaseService.GetConnection();

        using var command = connection.CreateCommand();

        command.CommandText = @"
            SELECT
                user_id,
                username,
                first_name,
                last_name,
                date_of_birth,
                pin_hash,
                pin_salt,
                failed_attempts,
                locked_until
            FROM Users
            WHERE username = $username;
        ";

        command.Parameters.AddWithValue(
            "$username", username.Trim());

        using var reader = command.ExecuteReader();

        if (reader.Read())
        {
            return ReadUser(reader);
        }

        return null;
    }

    // ==========================================
    // UPDATE USER INFORMATION
    // ==========================================

    public bool UpdateUser(User user)
    {
        ValidateUser(user);

        using var connection =
            _databaseService.GetConnection();

        using var command = connection.CreateCommand();

        command.CommandText = @"
            UPDATE Users
            SET
                username = $username,
                first_name = $firstName,
                last_name = $lastName,
                date_of_birth = $dateOfBirth
            WHERE user_id = $userId;
        ";

        AddUserParameters(command, user);

        command.Parameters.AddWithValue(
            "$userId", user.UserId);

        return command.ExecuteNonQuery() > 0;
    }

    // ==========================================
    // UPDATE AUTHENTICATION STATUS
    // ==========================================

    internal bool UpdateAuthenticationStatus(
        long userId,
        int failedAttempts,
        DateTimeOffset? lockedUntil)
    {
        if (failedAttempts < 0)
        {
            throw new ArgumentException(
                "Failed attempts cannot be negative.");
        }

        using var connection =
            _databaseService.GetConnection();

        using var command = connection.CreateCommand();

        command.CommandText = @"
            UPDATE Users
            SET
                failed_attempts = $failedAttempts,
                locked_until = $lockedUntil
            WHERE user_id = $userId;
        ";

        command.Parameters.AddWithValue(
            "$userId", userId);

        command.Parameters.AddWithValue(
            "$failedAttempts", failedAttempts);

        command.Parameters.AddWithValue(
            "$lockedUntil",
            lockedUntil.HasValue
                ? (object)lockedUntil.Value
                    .ToUniversalTime()
                    .ToString(
                        "O",
                        CultureInfo.InvariantCulture)
                : DBNull.Value);

        return command.ExecuteNonQuery() > 0;
    }

    // ==========================================
    // UPDATE PIN
    // ==========================================

    // The current PIN must be verified by the
    // authentication service before calling this method.

    internal bool UpdatePin(long userId, string newPin)
    {
        var (hash, salt) =
            _authenticationService.HashPin(newPin);

        using var connection =
            _databaseService.GetConnection();

        using var command = connection.CreateCommand();

        command.CommandText = @"
            UPDATE Users
            SET
                pin_hash = $pinHash,
                pin_salt = $pinSalt,
                failed_attempts = 0,
                locked_until = NULL
            WHERE user_id = $userId;
        ";

        command.Parameters.AddWithValue(
            "$userId", userId);

        command.Parameters.AddWithValue(
            "$pinHash", hash);

        command.Parameters.AddWithValue(
            "$pinSalt", salt);

        return command.ExecuteNonQuery() > 0;
    }

    // ==========================================
    // DELETE USER AND ALL RELATED DATA
    // ==========================================

    public bool DeleteUser(long userId)
    {
        if (userId <= 0)
        {
            throw new ArgumentException(
                "User ID must be greater than zero.");
        }

        using var connection =
            _databaseService.GetConnection();

        using var transaction =
            connection.BeginTransaction();

        try
        {
            // Delete child records first so this works even
            // when the foreign key does not use ON DELETE CASCADE.
            using (var paymentCommand =
                connection.CreateCommand())
            {
                paymentCommand.Transaction = transaction;

                paymentCommand.CommandText = @"
                    DELETE FROM PaymentRecord
                    WHERE user_id = $userId;
                ";

                paymentCommand.Parameters.AddWithValue(
                    "$userId", userId);

                paymentCommand.ExecuteNonQuery();
            }

            int deletedUsers;

            using (var userCommand =
                connection.CreateCommand())
            {
                userCommand.Transaction = transaction;

                userCommand.CommandText = @"
                    DELETE FROM Users
                    WHERE user_id = $userId;
                ";

                userCommand.Parameters.AddWithValue(
                    "$userId", userId);

                deletedUsers =
                    userCommand.ExecuteNonQuery();
            }

            if (deletedUsers == 0)
            {
                transaction.Rollback();
                return false;
            }

            transaction.Commit();
            return true;
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    // ==========================================
    // CONVERT DATABASE ROW TO USER OBJECT
    // ==========================================

    private static User ReadUser(SqliteDataReader reader)
    {
        return new User
        {
            UserId = reader.GetInt64(0),

            Username = reader.GetString(1),

            FirstName = reader.GetString(2),

            LastName = reader.GetString(3),

            DateOfBirth = DateOnly.ParseExact(
                reader.GetString(4),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture),

            PinHash = reader.GetString(5),

            PinSalt = reader.GetString(6),

            FailedAttempts = reader.GetInt32(7),

            LockedUntil = reader.IsDBNull(8)
                ? null
                : DateTimeOffset.ParseExact(
                    reader.GetString(8),
                    "O",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None)
        };
    }

    // ==========================================
    // ADD SQL PARAMETERS
    // ==========================================

    private static void AddUserParameters(
        SqliteCommand command,
        User user)
    {
        command.Parameters.AddWithValue(
            "$username", user.Username.Trim());

        command.Parameters.AddWithValue(
            "$firstName", user.FirstName.Trim());

        command.Parameters.AddWithValue(
            "$lastName", user.LastName.Trim());

        command.Parameters.AddWithValue(
            "$dateOfBirth",
            user.DateOfBirth.ToString(
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture));
    }

    // ==========================================
    // VALIDATE USER INFORMATION
    // ==========================================

    private static void ValidateUser(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrWhiteSpace(user.Username))
        {
            throw new ArgumentException(
                "Username cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(user.FirstName))
        {
            throw new ArgumentException(
                "First name cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(user.LastName))
        {
            throw new ArgumentException(
                "Last name cannot be empty.");
        }

        DateOnly today =
            DateOnly.FromDateTime(DateTime.Today);

        if (user.DateOfBirth == default ||
            user.DateOfBirth > today)
        {
            throw new ArgumentException(
                "Invalid date of birth.");
        }
    }
}
