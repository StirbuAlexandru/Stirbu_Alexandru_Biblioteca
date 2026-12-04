using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Trainers;
using Biblioteca.Data;
using Biblioteca.Models;

namespace Biblioteca.Services;

// Î5 · M2: codul de antrenare din aplicația consolă (Î4 · M1), mutat într-un serviciu
public class RecommenderTrainer(LibraryContext db, IWebHostEnvironment env)
{
    public async Task<(double Rmse, int Count)> TrainAsync()
    {
        // 1. citim evaluările din db.Rating și le transformăm în BookRating
        var ratings = await db.Rating.AsNoTracking()
            .Select(r => new BookRating
            {
                UserId = r.ReaderId,
                BookId = r.BookID,
                Rating = r.Stars
            })
            .ToListAsync();
        if (ratings.Count == 0)
            throw new InvalidOperationException("Nu există evaluări în baza de date. Importați întâi un fișier CSV.");

        // 2. același pipeline ca la Î4
        var ml = new MLContext(seed: 1);
        IDataView data = ml.Data.LoadFromEnumerable(ratings);
        var split = ml.Data.TrainTestSplit(data, testFraction: 0.2);

        var options = new MatrixFactorizationTrainer.Options
        {
            MatrixColumnIndexColumnName = "UserKey",
            MatrixRowIndexColumnName = "BookKey",
            LabelColumnName = "Label",
            NumberOfIterations = 20,
            ApproximationRank = 16
        };
        var pipeline = ml.Transforms.Conversion.MapValueToKey("UserKey", "UserId")
            .Append(ml.Transforms.Conversion.MapValueToKey("BookKey", "BookId"))
            .Append(ml.Recommendation().Trainers.MatrixFactorization(options));

        ITransformer model = pipeline.Fit(split.TrainSet);

        // 3. evaluăm pe setul de test și salvăm modelul peste cel vechi;
        //    PredictionEnginePool (watchForChanges: true) îl reîncarcă automat
        var metrics = ml.Regression.Evaluate(model.Transform(split.TestSet));
        var path = Path.Combine(env.ContentRootPath, "MLModels", "BookRecommender.zip");
        ml.Model.Save(model, data.Schema, path);

        return (metrics.RootMeanSquaredError, ratings.Count);
    }
}
