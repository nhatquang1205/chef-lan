using ChefLan.Commons.Results;
using ChefLan.Logic.Courses.Contracts.Requests;
using ChefLan.Logic.Courses.Contracts.Responses;

namespace ChefLan.Logic.Courses.Interfaces;

public interface IEnrollmentService
{
    /// <summary>
    /// Grants access to a whole course. A revoked or expired row is reactivated (and its expiry restarted);
    /// an enrollment that is still active is a 409, so a double grant cannot double-count a payment.
    /// </summary>
    Task<Result<CourseEnrollmentResponse>> GrantCourseAsync(
        GrantCourseAccessRequest request, long? staffId, CancellationToken cancellationToken = default);

    Task<Result<LessonEnrollmentResponse>> GrantLessonAsync(
        GrantLessonAccessRequest request, long? staffId, CancellationToken cancellationToken = default);

    Task<Result> RevokeCourseAsync(long enrollmentId, CancellationToken cancellationToken = default);

    Task<Result> RevokeLessonAsync(long enrollmentId, CancellationToken cancellationToken = default);

    Task<Result<CustomerAccessResponse>> GetCustomerAccessAsync(long customerId, CancellationToken cancellationToken = default);

    /// <summary>The signed-in customer's library: published courses they own whole or in part, newest grant first.</summary>
    Task<IReadOnlyList<MyCourseResponse>> ListMyCoursesAsync(long customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// What the website needs to personalise the catalog: the courses owned whole, and the reduced price of every
    /// published course not owned whose price drops because of shared modules the customer owns.
    /// </summary>
    Task<MyCatalogStateResponse> GetMyCatalogStateAsync(long customerId, CancellationToken cancellationToken = default);

    /// <summary>For a signed-in customer: whole-course ownership and owned lessons for one published course.</summary>
    /// <summary>For a signed-in staff account: everything published in the course is accessible.</summary>
    Task<Result<CourseAccessResponse>> GetStaffCourseAccessAsync(string courseSlug, CancellationToken cancellationToken = default);

    /// <summary>For a staff account without courses.view_all: it owns nothing.</summary>
    Task<Result<CourseAccessResponse>> GetNoCourseAccessAsync(string courseSlug, CancellationToken cancellationToken = default);

    Task<Result<CourseAccessResponse>> GetCourseAccessAsync(
        string courseSlug, long customerId, CancellationToken cancellationToken = default);

    /// <summary>The price of a course for a customer: list price, discounts for included courses they already have, final price.</summary>
    Task<Result<CourseQuoteResponse>> QuoteCourseAsync(long courseId, long customerId, CancellationToken cancellationToken = default);
}
