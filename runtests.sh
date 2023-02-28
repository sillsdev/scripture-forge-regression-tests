# Run the tests:
dotnet test SFTests/ -e server=Local > results.txt

# Send mail with the results of the tests
dotnet run --project=SendMail testconfig.json

